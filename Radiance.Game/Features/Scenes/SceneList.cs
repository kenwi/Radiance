using Radiance.Features.Editing;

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
/// The two scenes Page Up and Page Down cycle. The floor slot starts empty.
/// The floor scene fills it with <see cref="FillFloor"/> before the game is created.
/// </summary>
public static class SceneList
{
    static readonly IScene[] Scenes = [new OpenScene("light test"), new OpenScene("floor")];

    public static IReadOnlyList<IScene> All => Scenes;

    public static void FillFloor(IScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Scenes[1] = scene;
    }

    public static SceneEditor[] CreateEditors()
    {
        var editors = new SceneEditor[Scenes.Length];
        for (int i = 0; i < Scenes.Length; i++)
        {
            editors[i] = new SceneEditor();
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
