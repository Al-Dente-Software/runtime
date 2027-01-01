import { dotnet } from './_framework/dotnet.js'
try {
    const { runMain } = await dotnet.withConfig({ pthreadPoolInitialSize: 12, jsThreadBlockingMode: "DangerousAllowBlockingWait" }).create();
    console.log("PROBE EXIT " + await runMain("Mt.Probe.dll", []));
} catch (e) { console.log("PROBE CRASH " + (e?.stack ?? e)); }
