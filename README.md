# Radiance

A portable light test. The same game runs in a browser page and in a desktop window.
Walls and lights are painted into one grid, and both lighting passes read that grid.
Each light adds the angle of its cell, and a wall on the way blocks it. A light does not
block. `G` selects the CPU or the GPU pass. Page Up and Page Down cycle the light test,
the floor, and a stress grid at half the field resolution. The floor is Dungeon1: its
tiles are the ground, and its walls and torches are that scene's own strokes. The HUD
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

Pages is not serving that URL yet. This repository is private, and the current GitHub plan does not include Pages for private repositories. Make the repository public, or use a plan that includes Pages for private repositories, then set Settings, Pages, Build and deployment, Source to GitHub Actions. The next push to `main` publishes the site at the URL above.

Pull requests and pushes to `main` restore the solution, build it, run `dotnet test`, and publish `Radiance.Web`.

## Drawing

- Drag to paint. `1` wall, `2` light, `3` erase. Right-drag erases.
- `-` and `+` set the light intensity before the stroke. `Q` cycles the light color. `[` `]` change the brush.
- `Tab` swaps wall and light. Page Up and Page Down cycle scene.
- `M` toggles a light that sits on the pointer and uses the current intensity.
- `Z` undoes the last stroke. `C` clears the field.
- `G` switches the lighting pass. The test starts on the GPU pass, because the template draws with raylib on the GPU.
- Solve time and frame time are drawn for whichever pass is running.
- `F` toggles fullscreen. `Esc` quits.

The square field is letterboxed inside the frame. The pointer is converted from the
canvas into that field before a stroke is placed, including the web canvas scale.
The brush, the intensity and both solvers are shared by every scene.
