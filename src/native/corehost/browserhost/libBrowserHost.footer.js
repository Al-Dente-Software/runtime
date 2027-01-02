//! Licensed to the .NET Foundation under one or more agreements.
//! The .NET Foundation licenses this file to you under the MIT license.

/**
 * This is root of **Emscripten library** that would become part of `dotnet.native.js`
 * It implements the corehost and JS related to runtime hosting.
 */

/* eslint-disable no-undef */
function libBrowserHostFactory() {
    // this executes the function at link time in order to capture exports
    // this is what Emscripten does for linking JS libraries
    // https://emscripten.org/docs/porting/connecting_cpp_and_javascript/Interacting-with-code.html#javascript-limits-in-library-files
    // it would execute the code at link time and call .toString() on functions to move it to the final output
    // this process would loose any closure references, unless they are passed to `__deps` and also explicitly given to the linker
    // JS name mangling and minification also applies, see src\native\rollup.config.defines.js and `reserved` there
    const exports = {};
    libBrowserHost(exports);

    // libBrowserHostFn is too complex for acorn-optimizer.mjs to find the dependencies
    // NOTE: wasm_load_icu_data is NOT listed here because it's only available when
    // InvariantGlobalization != true. The loadIcuData() JS code is only called when
    // ICU data is present, so the symbol doesn't need to be a hard link-time dependency.
    let explicitDeps = [
        "BrowserHost_CreateHostContract",
        "BrowserHost_InitializeDotnet",
        "BrowserHost_ExecuteAssembly",
        "BrowserHost_ShutdownDotnet",
    ];
    if (PTHREADS) {
        explicitDeps.push("BrowserHost_RegisterAssembly", "BrowserHost_StartMainThread",
            "BrowserHost_PostMainAssembly", "BrowserHost_StartMainInterop", "BrowserHost_GetMainThread",
            "BrowserHost_StopMainThread", "BrowserHost_TryJoinMainThread", "$PThread");
    }
    let commonDeps = [
        "$DOTNET",
        "$ENV",
        "$FS",
        "$libBrowserHostFn",
        ...explicitDeps
    ];
    const mergeBrowserHost = {
        $BROWSER_HOST: {
            r2rImages: [],
            attachedR2RImages: 0,
            // Called on the runtime owner for each installed image, before it starts a thread.
            shareR2RImage: (image) => {
                BROWSER_HOST.r2rImages.push(image);
                for (const worker of PThread.unusedWorkers) {
                    worker.postMessage({ dotnetR2RModules: [image] });
                }
            },
            // Each worker has its own function table, which needs the image in the same place as the owner's.
            attachR2RImages: () => {
                const images = dotnetWorkerR2RModules;
                for (; BROWSER_HOST.attachedR2RImages < images.length; BROWSER_HOST.attachedR2RImages++) {
                    const image = images[BROWSER_HOST.attachedR2RImages];
                    if (wasmTable.length > image.tableBase) {
                        throw new Error(`The function table of this thread has ${wasmTable.length} entries, a ReadyToRun image needs its range at ${image.tableBase}.`);
                    }
                    wasmTable.grow(image.tableBase + image.tableSize - wasmTable.length);
                    const instance = new WebAssembly.Instance(image.module, {
                        webcil: {
                            memory: wasmMemory,
                            __memory_base: new WebAssembly.Global({ value: "i32", mutable: false }, image.payloadPtr),
                            __table_base: new WebAssembly.Global({ value: "i32", mutable: false }, image.tableBase),
                            __indirect_function_table: wasmTable,
                            __stack_pointer: wasmExports.__stack_pointer,
                            __coreclr_wasm_rtlrestorecontext_tag: wasmExports.__coreclr_wasm_rtlrestorecontext_tag,
                            __async_continuation: wasmExports.__async_continuation,
                        }
                    });
                    if (instance.exports.webcilVersion.value !== 3) {
                        throw new Error("A thread can only attach an owner-installed ReadyToRun image.");
                    }
                }
            },
            initializeR2RSharing: () => {
                if (ENVIRONMENT_IS_PTHREAD) {
                    const threadInitTLS = PThread.threadInitTLS;
                    PThread.threadInitTLS = function () {
                        threadInitTLS.call(PThread);
                        BROWSER_HOST.attachR2RImages();
                    };
                } else {
                    const loadWasmModuleToWorker = PThread.loadWasmModuleToWorker;
                    PThread.loadWasmModuleToWorker = function (worker) {
                        const loaded = loadWasmModuleToWorker.call(PThread, worker);
                        if (BROWSER_HOST.r2rImages.length > 0) {
                            worker.postMessage({ dotnetR2RModules: BROWSER_HOST.r2rImages });
                        }
                        return loaded;
                    };
                }
            },
            selfInitialize: () => {
                if (typeof PThread !== "undefined") {
                    BROWSER_HOST.initializeR2RSharing();
                }
                if (typeof dotnetInternals !== "undefined") {
                    BROWSER_HOST.dotnetInternals = dotnetInternals;

                    const exports = {};
                    libBrowserHostFn(exports);
                    exports.dotnetInitializeModule(dotnetInternals);
                    BROWSER_HOST.assignExports(exports, BROWSER_HOST);
                }
            },
        },
        $libBrowserHostFn: libBrowserHost,
        $BROWSER_HOST__postset: "BROWSER_HOST.selfInitialize()",
        $BROWSER_HOST__deps: commonDeps,
    };

    let assignExportsBuilder = "";
    let explicitImportsBuilder = "";
    for (const exportName of Reflect.ownKeys(exports)) {
        const name = String(exportName);
        if (name === "dotnetInitializeModule" || (PTHREADS && name === "BrowserHost_ExternalAssemblyProbe")) continue;
        if (name === "BrowserHost_NotifyMainRequest") {
            if (PTHREADS) {
                mergeBrowserHost[name] = function (status) {
                    BROWSER_HOST["notifyMainRequest"](status);
                };
                mergeBrowserHost.BrowserHost_NotifyMainRequest__proxy = "sync";
                mergeBrowserHost.BrowserHost_NotifyMainRequest__sig = "vi";
                assignExportsBuilder += `BROWSER_HOST["notifyMainRequest"] = exports.${name};\n`;
            }
            continue;
        }
        // On memory64 Emscripten converts the BigInt pointer arguments inside the library function it
        // generates for a __sig, so replacing that function at runtime would drop the conversion. Keep
        // the generated function and forward to the implementation instead. The property is quoted so
        // that no minifier renames it, because assignExports is built from a string.
        // assignExports writes every export, so keep them all even when no native code imports them.
        commonDeps.push(name);
        if (name === "BrowserHost_ExternalAssemblyProbe" && MEMORY64) {
            mergeBrowserHost[name] = function (path, data, size) {
                return BROWSER_HOST["externalAssemblyProbe"](path, data, size);
            };
            assignExportsBuilder += `BROWSER_HOST["externalAssemblyProbe"] = exports.${name};\n`;
        } else {
            mergeBrowserHost[name] = () => "dummy";
            assignExportsBuilder += `exports.${String(name)}.sig = _${String(name)}.sig; _${String(name)} = exports.${String(name)};\n`;
        }
    }
    for (const importName of explicitDeps) {
        explicitImportsBuilder += `_${importName}();\n`;
    }
    mergeBrowserHost.$BROWSER_HOST.assignExports = new Function("exports", assignExportsBuilder);
    mergeBrowserHost.$BROWSER_HOST.explicitImports = new Function(explicitImportsBuilder);

    autoAddDeps(mergeBrowserHost, "$BROWSER_HOST");
    if (MEMORY64) {
        mergeBrowserHost.BrowserHost_ExternalAssemblyProbe__sig = "ippp";
    }
    addToLibrary(mergeBrowserHost);
}

libBrowserHostFactory();
