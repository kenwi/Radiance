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
/// The scenes Page Up and Page Down cycle: the light test, the floor slot, then the
/// stress grid. The floor slot starts empty. The floor scene fills it with
/// <see cref="FillFloor"/> before the game is created.
/// </summary>
public static class SceneList
{
    public const int Stress = 2;

    static readonly IScene[] Scenes =
    [
        new OpenScene("light test"),
        new OpenScene("floor"),
        new OpenScene("stress"),
    ];

    public static IReadOnlyList<IScene> All => Scenes;

    public static void FillFloor(IScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Scenes[1] = scene;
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
