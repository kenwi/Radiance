using Radiance.App;
using Radiance.Features.Dungeon;
using Radiance.Features.TileLab;
using Rayforge;
using Rayforge.Desktop;

// Fill the dungeon and floor slots before the game is constructed. Its constructor seeds each scene's strokes.
DungeonScene.Install();
FloorScene.Install();
TileLabScene.Install();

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
