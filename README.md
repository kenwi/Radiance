# Radiance

A portable light test. The same game runs in a browser page and in a desktop window.
Walls and lights are painted into one grid, and both lighting passes read that grid.
Each light adds the angle of its cell, and a wall on the way blocks it. A light does not
block. `G` selects the CPU or the GPU pass. Page Up and Page Down cycle the light test,
the dungeon, the floor, a tile painter, and a stress grid at half the field resolution. The dungeon is
Dungeon1: its tiles are the ground, and its walls and torches are that scene's own strokes.
The floor is only the plain floor tiles. Each pixel of a 16 by 16 tile is one
texture cell, and that texture stays at 64. `R` doubles the light grid from 64
up to 2048, then returns to 64. The light result is stretched over the same
field. A wall fills every light cell of its texture pixel, so it gets thicker
as the light grid grows. Pixels darker than the plain floor are walls, and
neighboring tiles alternate across the field. The HUD
shows solve time and frame time on every scene.

## Run

```bash
dotnet test Radiance.slnx
dotnet run --project Radiance.Web
dotnet run --project Radiance.Desktop
```

The web host prints a local URL. The desktop host opens a 1280x720 window.

## Browser

The published web host is deployed from `main` to GitHub Pages:

https://kenwi.github.io/Radiance/

Pull requests and pushes to `main` restore the solution, build it, run `dotnet test`, and publish `Radiance.Web`. A push to `main` deploys that site to the URL above.

## Drawing

- Drag to paint. `1` wall, `2` light, `3` erase. Right-drag erases.
- `-` and `+` set the light intensity before the stroke. `Q` cycles the light color. `[` `]` change the brush.
- `Tab` swaps wall and light. Page Up and Page Down cycle scene.
- `M` toggles a light that sits on the pointer and uses the current intensity.
- On the tile scene, pick a 16 by 16 cut from `walls_floor.png` in the palette, left-click to place, and right-click a placed tile to copy it. `L` toggles lighting (off by default so every tile stays visible). `Shift+Up` and `Shift+Down` zoom the field.
- `Z` undoes the last stroke. `C` clears the field.
- `G` switches the lighting pass. The test starts on the GPU pass, because the template draws with raylib on the GPU.
- `R` doubles the light grid from 64 through 128, 256, 512 and 1024 up to 2048, then back to 64. `Shift+R` steps the other way. `Ctrl+R` sets the light grid to half the window from the desktop and web hosts. On 1280 by 720 that is 344 cells, one cell per 2 by 2 pixels of the field. The texture stays the same size.
- Solve time and frame time are drawn for whichever pass is running.
- `F` toggles fullscreen. `Esc` quits.

The square field is letterboxed inside the frame. The pointer is converted from the
canvas into that field before a stroke is placed, including the web canvas scale.
The brush, the intensity and both solvers are shared by every scene.
