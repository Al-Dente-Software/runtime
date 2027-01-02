// ?page starts the runtime on the page, as Godot needs, instead of in a worker
if (location.search.includes('page')) globalThis.dotnetHostOnPage = true;
const { dotnet } = await import('./_framework/dotnet.js');
try {
    const { runMain } = await dotnet.withConfig({ pthreadPoolInitialSize: 12, jsThreadBlockingMode: "DangerousAllowBlockingWait" }).create();
    console.log("PROBE EXIT " + await runMain("Mt.Probe.dll", []));
} catch (e) { console.log("PROBE CRASH " + (e?.stack ?? e)); }
