# Radiance

A portable light test. The same game runs in a browser page and in a desktop window.
Walls and lights are painted into one grid, and both lighting passes read that grid.
Each light adds the angle of its cell, and a wall on the way blocks it. `G` selects
the CPU or the GPU pass. Page Up and Page Down switch between the light test and the floor.
The floor is Dungeon1: its tiles are the ground, and its walls and torches are that scene's own strokes.
The brush, `-` / `+` intensity and `G` are shared by both scenes.

## Run

```bash
dotnet test Radiance.slnx
dotnet run --project Radiance.Web
dotnet run --project Radiance.Desktop
```

The web host prints a local URL. The desktop host opens a 1280x720 window.

## Drawing

- Drag to paint. `1` wall, `2` light, `3` erase. Right-drag erases.
- `-` and `+` set the light intensity before the stroke. `Q` cycles the light color. `[` `]` change the brush.
- `Tab` swaps wall and light. Page Up and Page Down switch scene.
- `Z` undoes the last stroke. `C` clears the field.
- `G` switches the lighting pass. The test starts on the GPU pass, because the template draws with raylib on the GPU.
- `F` toggles fullscreen. `Esc` quits.

The square field is letterboxed inside the frame. The pointer is converted from the
canvas into that field before a stroke is placed, including the web canvas scale.
