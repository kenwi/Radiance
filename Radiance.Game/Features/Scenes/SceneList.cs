using Radiance.Features.Editing;
using Radiance.Features.Input;

namespace Radiance.Features.Scenes;

/// <summary>
/// One field in the test. Drawing and both solvers stay on the game.
/// A scene only decides which strokes are already there when it is opened.
/// </summary>
public interface IScene
{
    string Name { get; }

    void Seed(SceneEditor editor);
}

/// <summary>
/// The scenes Page Up and Page Down cycle: the light test, the dungeon, the floor, the tile
/// painter, then the stress grid. The dungeon and floor slots start empty. Each scene fills its slot before the
/// game is created.
/// </summary>
public static class SceneList
{
    public const int Dungeon = 1;

    public const int Floor = 2;

    public const int TileLab = 3;

    public const int Stress = 4;

    static readonly IScene[] Scenes =
    [
        new OpenScene("light test"),
        new OpenScene("dungeon"),
        new OpenScene("floor"),
        new OpenScene("tiles"),
        new OpenScene("stress"),
    ];

    public static IReadOnlyList<IScene> All => Scenes;

    public static void FillDungeon(IScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Scenes[Dungeon] = scene;
    }

    public static void FillFloor(IScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Scenes[Floor] = scene;
    }

    public static void FillTileLab(IScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Scenes[TileLab] = scene;
    }

    public static SceneEditor[] CreateEditors() => CreateEditors(FieldFrame.HalfCells(1280, 720, 16f));

    public static SceneEditor[] CreateEditors(int stressCells)
    {
        var editors = new SceneEditor[Scenes.Length];
        for (int i = 0; i < Scenes.Length; i++)
        {
            int cells = i == Stress ? Math.Max(1, stressCells) : SceneEditor.DefaultCells;
            editors[i] = new SceneEditor(cells);
            Scenes[i].Seed(editors[i]);
        }

        return editors;
    }

    sealed class OpenScene(string name) : IScene
    {
        public string Name { get; } = name;

        public void Seed(SceneEditor editor)
        {
        }
    }
}
