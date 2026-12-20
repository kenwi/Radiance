# Radiance

A portable light test. The same game runs in a browser page and in a desktop window.
Walls and lights are painted into one grid, and both lighting passes read that grid.
The GPU pass marches visibility rays in a fragment shader. The CPU pass is a reciprocal
radiance cascade. `G` selects which one draws. A solid cell stops the light.

## Run

```bash
dotnet test Radiance.slnx
dotnet run --project Radiance.Web
dotnet run --project Radiance.Desktop
```

The web host prints a local URL. The desktop host opens a 1280x720 window.

## Drawing

- Drag to paint. `1` wall, `2` light, `3` erase. Right-drag erases.
- `Tab` swaps wall and light. `Q` cycles the light color. `[` `]` change the brush.
- `Z` undoes the last stroke. `C` clears the field.
- `G` switches the lighting pass. The test starts on the GPU march, because the template draws with raylib on the GPU. The other pass is the CPU cascade.
- `F` toggles fullscreen. `Esc` quits.

The square field is letterboxed inside the frame. The pointer is converted from the
canvas into that field before a stroke is placed, including the web canvas scale.
