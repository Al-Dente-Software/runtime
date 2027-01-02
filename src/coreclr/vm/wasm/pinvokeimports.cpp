// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

// Emitted by the portable call-helper scanner. Prebuilt runtimes need not define it.
// This file is compiled with -fPIC, because the address of a symbol that the link can leave undefined
// has to be relocatable when the runtime is an Emscripten MAIN_MODULE.
struct WasmPInvokeImport;
extern "C" const WasmPInvokeImport g_WasmPInvokeImports[] __attribute__((weak));

const WasmPInvokeImport* GetWasmPInvokeImports()
{
    return g_WasmPInvokeImports;
}
