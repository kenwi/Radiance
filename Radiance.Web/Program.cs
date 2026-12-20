using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Radiance.App;
using Radiance.Features.Dungeon;
using Radiance.Features.TileLab;
using Rayforge;
using Rayforge.Web;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

// Fill the dungeon and floor slots before the game is constructed. Its constructor seeds each scene's strokes.
DungeonScene.Install();
FloorScene.Install();
TileLabScene.Install();

builder.RootComponents.Add<Radiance.Web.App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The web host is only configuration. Game rules, assets and rendering belong in Radiance.Game.
builder.Services.AddRayforge<LightTestGame>(options =>
{
    options.Title = "Radiance";
    options.Width = 1280;
    options.Height = 720;
    options.ScaleMode = CanvasScaleMode.Fit;
    options.AssetMode = AssetMode.Bundled;
    options.EnableAudio = false;
    options.RequireUserGesture = false;
});

await builder.Build().RunAsync();
