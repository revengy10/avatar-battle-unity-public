using UnityEditor;
using UnityEngine;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// Repeatable animation preview. Damage/resources remain Flutter-authoritative.
public class CombatScenarioWindow : EditorWindow
{
    readonly string[] fighters = { "knight", "martial_hero", "fantasy_warrior", "medieval_king", "evil_wizard", "warrior", "adventurer", "bringer_of_death", "huntress", "samurai" };
    int heroIndex, enemyIndex = 7;
    float distance = 2.4f;
    bool freezeEnemy = true;
    [MenuItem("Avatar Battle/Animation Lab")]
    static void Open() => GetWindow<CombatScenarioWindow>("Animation Lab");

    void OnGUI()
    {
        EditorGUILayout.HelpBox("Play mode: preview authored contacts, movement and poses. Verify damage and stamina in the Flutter app.", MessageType.Info);
        heroIndex = EditorGUILayout.Popup("Hero", heroIndex, fighters);
        enemyIndex = EditorGUILayout.Popup("Enemy", enemyIndex, fighters);
        distance = EditorGUILayout.Slider("Distance", distance, 1f, 6f);
        freezeEnemy = EditorGUILayout.Toggle("Freeze enemy", freezeEnemy);
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
        {
            if (GUILayout.Button("Reset this scenario"))
            {
                var hero = GameObject.Find("hero"); var enemy = GameObject.Find("enemy");
                if (hero == null || enemy == null) return;
                var a = hero.GetComponent<HeroCommands>(); var b = enemy.GetComponent<HeroCommands>();
                a.Command("reset"); b.Command("reset");
                a.Command("fighter:" + fighters[heroIndex]); b.Command("fighter:" + fighters[enemyIndex]);
                var hp = hero.transform.position; var ep = enemy.transform.position;
                hero.transform.position = new Vector3(-distance / 2, hp.y, hp.z);
                enemy.transform.position = new Vector3(distance / 2, ep.y, ep.z);
                hero.GetComponent<FighterSwitcher>().RefreshFacing();
                enemy.GetComponent<FighterSwitcher>().RefreshFacing();
                b.Command(freezeEnemy ? "freeze:1" : "freeze:0");
            }
            if (GUILayout.Button("Play special"))
                GameObject.Find("hero")?.GetComponent<HeroCommands>()?.Command("ability:" + fighters[heroIndex]);
        }
        if (GUILayout.Button("Regenerate special clips")) ConfigureSpecialAttacks.Apply();
    }
}

class PrepareSpecialAttacksForBuild : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report) => ConfigureSpecialAttacks.Apply();
}
