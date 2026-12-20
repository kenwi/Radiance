using Radiance.App;
using Radiance.Features.Dungeon;
using Rayforge;
using Rayforge.Desktop;

// Fill the floor slot before the game is constructed. Its constructor seeds each scene's strokes.
FloorScene.Install();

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
