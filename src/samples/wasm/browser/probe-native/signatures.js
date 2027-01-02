// Signatures of the JS functions which native code takes the address of, needed with MAIN_MODULE.
addToLibrary({
    SystemJS_MarkAsyncMain__sig: "v",
    SystemJS_RejectMainPromise__sig: "vpipi",
    SystemJS_ResolveMainPromise__sig: "vi",
    SystemJS_GetLocaleInfo__sig: "ppipipip",
    SystemInteropJS_CancelPromise__sig: "vi",
    SystemInteropJS_CancelPromisePost__sig: "vpi",
    SystemInteropJS_InvokeJSFunction__sig: "vip",
    SystemInteropJS_InvokeJSFunctionSend__sig: "vpip",
    SystemInteropJS_InvokeJSImportAsyncPost__sig: "vppp",
    SystemInteropJS_InvokeJSImportSync__sig: "vpp",
    SystemInteropJS_InvokeJSImportSyncSend__sig: "vppp",
    SystemInteropJS_ReleaseCSOwnedObject__sig: "vi",
    SystemInteropJS_ReleaseCSOwnedObjectPost__sig: "vpi",
    SystemInteropJS_ResolveOrRejectPromise__sig: "vp",
    SystemInteropJS_ResolveOrRejectPromisePost__sig: "vpp",
});
