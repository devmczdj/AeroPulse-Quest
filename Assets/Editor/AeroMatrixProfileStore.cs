using System;
using UnityEngine;

// Editor-only helper so the matrix capture can use a disposable profile store
// instead of touching the user's real layout-profiles-v1.json.
public static class AeroMatrixProfileStore
{
    static IDisposable scope;

    public static void Begin(string path)
    {
        End();
        if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        var hud = UnityEngine.Object.FindAnyObjectByType<PinchHudExperiment>();
        if (hud == null || hud.Profiles == null) throw new InvalidOperationException("HUD profiles missing");
        scope = hud.Profiles.UseStoreForChecks(path);
    }

    public static void End()
    {
        if (scope == null) return;
        scope.Dispose();
        scope = null;
    }
}
