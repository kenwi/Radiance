using Radiance.App;
using Rayforge;
using Rayforge.Desktop;

// The desktop host is only configuration. The same LightTestGame class runs in the browser.
DesktopRunner.Run<LightTestGame>(new GameOptions
{
    Title = "Radiance",
    Width = 1280,
    Height = 720,
    ScaleMode = CanvasScaleMode.Fit,
    AssetMode = AssetMode.Bundled,
    EnableAudio = false,
});
