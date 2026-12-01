using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// 戦闘シミュレーターのエディタウィンドウ（メニュー：BreakTactics > 戦闘シミュレーター）。
// 職業×敵の組み合わせごとに戦闘を繰り返し、勝率を集計する。戦闘処理は BattleSimulator が担う。
public sealed class BattleSimulatorWindow : EditorWindow
{
    private const string PendingRunKey = "BreakTactics.BattleSimulator.PendingRun";
    private const float NameColumnWidth = 110f;
    private const float CellWidth = 84f;
    private const float CellHeight = 22f;
    private const int ProgressInterval = 25;

    private enum LoadoutMode
    {
        AllLoadouts,
        Fixed
    }

    [Serializable]
    private sealed class ClassPick
    {
        public PlayerData player;
        public List<SkillData> skills = new List<SkillData>();
    }

    [Serializable]
    private sealed class Cell
    {
        public int battles;
        public int wins;
        public int timeouts;
        public int errors;
        public long winTurnSum;
        public double winHpRateSum;
        public string firstError;

        public float WinRate => battles > 0 ? (float)wins / battles : float.NaN;
        public float TimeoutRate => battles > 0 ? (float)timeouts / battles : float.NaN;
        public float AverageWinTurns => wins > 0 ? (float)winTurnSum / wins : float.NaN;
        public float AverageWinHpRate => wins > 0 ? (float)(winHpRateSum / wins) : float.NaN;

        public void Add(Cell other)
        {
            battles += other.battles;
            wins += other.wins;
            timeouts += other.timeouts;
            errors += other.errors;
            winTurnSum += other.winTurnSum;
            winHpRateSum += other.winHpRateSum;
            if (string.IsNullOrEmpty(firstError))
            {
                firstError = other.firstError;
            }
        }
    }

    [Serializable]
    private sealed class LoadoutResult
    {
        public string label;
        public List<Cell> cells = new List<Cell>();

        public float MeanWinRate => Mean(cells.Select(c => c.WinRate));

        public float ClearRate => ThreeBattleClearRate(cells.Select(c => c.WinRate).ToList());
    }

    [Serializable]
    private sealed class ClassResult
    {
        public string className;
        public List<LoadoutResult> loadouts = new List<LoadoutResult>();
    }

    [Serializable]
    private sealed class Report
    {
        public string settingsText;
        public List<string> enemyNames = new List<string>();
        public List<ClassResult> classes = new List<ClassResult>();
        public int totalBattles;
        public int totalErrors;
        public string firstError;
        public double seconds;
        public bool cancelled;
    }

    [SerializeField] private BattleSimulator.Settings settings = new BattleSimulator.Settings();
    [SerializeField] private LoadoutMode loadoutMode = LoadoutMode.AllLoadouts;
    [SerializeField] private List<PlayerData> classes = new List<PlayerData>();
    [SerializeField] private List<SkillData> commonSkills = new List<SkillData>();
    [SerializeField] private List<EnemyData> enemies = new List<EnemyData>();
    [SerializeField] private List<ClassPick> picks = new List<ClassPick>();
    [SerializeField] private bool stopPlayModeAfterRun = true;
    [SerializeField] private bool showData;
    [SerializeField] private bool showPlayerStats;
    [SerializeField] private bool showDetails;
    [SerializeField] private string dataSourceText;
    [SerializeField] private Report report;

    private SerializedObject serializedWindow;
    private Vector2 scroll;
    private GUIStyle cellStyle;
    private GUIStyle headerStyle;

    [MenuItem("BreakTactics/戦闘シミュレーター")]
    public static void Open()
    {
        GetWindow<BattleSimulatorWindow>("戦闘シミュレーター");
    }

    [InitializeOnLoadMethod]
    private static void RegisterPlayModeHook()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    // Playモード外で実行した場合は、Playモード移行後に自動で実行する。
    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PendingRunKey, false))
        {
            return;
        }

        SessionState.EraseBool(PendingRunKey);
        EditorApplication.delayCall += () => GetWindow<BattleSimulatorWindow>("戦闘シミュレーター").RunNow(true);
    }

    private void OnEnable()
    {
        serializedWindow = new SerializedObject(this);
        if (classes.Count == 0 && enemies.Count == 0)
        {
            LoadFromScene();
        }
    }

    private void OnGUI()
    {
        EnsureStyles();
        scroll = EditorGUILayout.BeginScrollView(scroll);
        DrawSettings();
        EditorGUILayout.Space(6f);
        DrawData();
        if (loadoutMode == LoadoutMode.Fixed)
        {
            EditorGUILayout.Space(6f);
            DrawFixedLoadouts();
        }

        EditorGUILayout.Space(8f);
        DrawRunButton();
        EditorGUILayout.Space(10f);
        DrawReport();
        EditorGUILayout.EndScrollView();
    }

    // ---- 設定 ----

    private void DrawSettings()
    {
        EditorGUILayout.LabelField("設定", EditorStyles.boldLabel);
        string[] policyNames = Enum.GetValues(typeof(BattleSimulator.PlayerPolicy))
            .Cast<BattleSimulator.PlayerPolicy>()
            .Select(BattleSimulator.GetPolicyName)
            .ToArray();
        settings.policy = (BattleSimulator.PlayerPolicy)EditorGUILayout.Popup("プレイヤーの行動", (int)settings.policy, policyNames);
        EditorGUILayout.HelpBox(GetPolicyDescription(settings.policy), MessageType.None);

        loadoutMode = (LoadoutMode)EditorGUILayout.Popup(
            "編成",
            (int)loadoutMode,
            new[] { "全編成を総当たり（固有2つ×共通3つのすべて）", "指定した編成だけ" });
        settings.battlesPerMatchup = Mathf.Max(1, EditorGUILayout.IntField("1組あたりの戦闘回数", settings.battlesPerMatchup));
        settings.maxTurns = Mathf.Max(1, EditorGUILayout.IntField("最大ターン数（超えたら時間切れ）", settings.maxTurns));
        settings.seed = EditorGUILayout.IntField("乱数シード（0 = 毎回ランダム）", settings.seed);
        stopPlayModeAfterRun = EditorGUILayout.Toggle("実行後にPlayモードを終了", stopPlayModeAfterRun);

        showPlayerStats = EditorGUILayout.Foldout(showPlayerStats, "プレイヤーの会心・命中（シーンの値を読み込み済み）", true);
        if (showPlayerStats)
        {
            EditorGUI.indentLevel++;
            settings.playerCritRate = EditorGUILayout.Slider("会心率", settings.playerCritRate, 0f, 1f);
            settings.playerCritMultiplier = EditorGUILayout.FloatField("会心倍率", settings.playerCritMultiplier);
            settings.playerBaseAccuracy = EditorGUILayout.Slider("通常攻撃の命中率", settings.playerBaseAccuracy, 0f, 1f);
            settings.enemyBaseAccuracy = EditorGUILayout.Slider("敵の通常攻撃の命中率", settings.enemyBaseAccuracy, 0f, 1f);
            EditorGUI.indentLevel--;
        }
    }

    private static string GetPolicyDescription(BattleSimulator.PlayerPolicy policy)
    {
        switch (policy)
        {
            case BattleSimulator.PlayerPolicy.NormalAttackOnly:
                return "スキルを使わず、壊れていない部位（脚→顔→手）を通常攻撃する。予告中は手を狙う。";
            case BattleSimulator.PlayerPolicy.Random:
                return "使えるスキルと通常攻撃から無作為に選び、狙う部位も無作為に選ぶ。比較用の下限の目安。";
            default:
                return "毒なら解毒、HP35%以下なら回復。予告された技は手を壊して妨害し、妨害できない大技の直前は堅守。" +
                    "狂化・不屈の雄叫び・マナチャージは条件を満たしたら使う。それ以外は、部位破壊（脚→顔→手を重視）と" +
                    "本体ダメージの期待値が最も高い攻撃を選ぶ。カウンター中は反射で倒れない攻撃にする。狙い澄ましはカウンター中だけ使う。";
        }
    }

    // ---- 対象データ ----

    private void DrawData()
    {
        showData = EditorGUILayout.Foldout(showData, $"対象データ（職業 {classes.Count} / 共通スキル {commonSkills.Count} / 敵 {enemies.Count}）", true);
        if (!showData)
        {
            return;
        }

        serializedWindow.Update();
        EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(classes)), new GUIContent("職業（Class Skills から固有スキルを読む）"), true);
        EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(commonSkills)), new GUIContent("共通スキル"), true);
        EditorGUILayout.PropertyField(serializedWindow.FindProperty(nameof(enemies)), new GUIContent("敵"), true);
        if (serializedWindow.ApplyModifiedProperties())
        {
            SyncPicks();
        }

        if (GUILayout.Button("開いているシーンから読み込み直す"))
        {
            LoadFromScene();
        }

        if (!string.IsNullOrEmpty(dataSourceText))
        {
            EditorGUILayout.HelpBox(dataSourceText, MessageType.Info);
        }
    }

    private void LoadFromScene()
    {
        var sources = new List<string>();
        var controller = Object.FindFirstObjectByType<BossRushBattleController>();
        if (controller != null)
        {
            var so = new SerializedObject(controller);
            classes = ReadObjectArray<PlayerData>(so.FindProperty("classOptions"), "player");
            commonSkills = ReadObjectArray<SkillData>(so.FindProperty("commonSkills"), null);
            sources.Add("職業と共通スキル：シーンの BossRushBattleController");
        }
        else
        {
            classes = FindAllAssets<PlayerData>();
            sources.Add("職業：プロジェクト内のすべての職業データ（BossRush シーンが開いていないため）");
            sources.Add("共通スキル：BossRush シーンを開いて読み込み直すか、手で追加してください");
        }

        var runController = Object.FindFirstObjectByType<BossRushRunController>();
        if (runController != null)
        {
            enemies = ReadObjectArray<EnemyData>(new SerializedObject(runController).FindProperty("enemyCandidates"), null);
            sources.Add("敵：シーンの BossRushRunController の敵候補");
        }
        else
        {
            enemies = FindAllAssets<EnemyData>();
            sources.Add("敵：プロジェクト内のすべての敵データ");
        }

        var battleManager = Object.FindFirstObjectByType<BattleManager>();
        if (battleManager != null)
        {
            var so = new SerializedObject(battleManager);
            settings.playerBaseAccuracy = so.FindProperty("playerBaseAccuracy")?.floatValue ?? settings.playerBaseAccuracy;
            settings.enemyBaseAccuracy = so.FindProperty("enemyBaseAccuracy")?.floatValue ?? settings.enemyBaseAccuracy;
            if (battleManager.player != null)
            {
                settings.playerCritRate = battleManager.player.critRate;
                settings.playerCritMultiplier = battleManager.player.critMultiplier;
            }

            sources.Add("会心・命中：シーンの BattleManager とその Player");
        }

        dataSourceText = string.Join("\n", sources);
        SyncPicks();
        serializedWindow?.Update();
        Repaint();
    }

    private static List<T> ReadObjectArray<T>(SerializedProperty array, string relativeField) where T : Object
    {
        var list = new List<T>();
        if (array == null || !array.isArray)
        {
            return list;
        }

        for (int i = 0; i < array.arraySize; i++)
        {
            SerializedProperty element = array.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(relativeField))
            {
                element = element.FindPropertyRelative(relativeField);
            }

            if (element != null && element.objectReferenceValue is T value)
            {
                list.Add(value);
            }
        }

        return list;
    }

    private static List<T> FindAllAssets<T>() where T : Object
    {
        return AssetDatabase.FindAssets("t:" + typeof(T).Name)
            .Select(AssetDatabase.GUIDToAssetPath)
            .Select(AssetDatabase.LoadAssetAtPath<T>)
            .Where(asset => asset != null)
            .OrderBy(asset => asset.name)
            .ToList();
    }

    // ---- 指定編成 ----

    private void SyncPicks()
    {
        picks.RemoveAll(p => p == null || p.player == null || !classes.Contains(p.player));
        foreach (PlayerData player in classes.Where(c => c != null))
        {
            if (picks.Any(p => p.player == player))
            {
                continue;
            }

            var pick = new ClassPick { player = player };
            pick.skills.AddRange(ClassCandidates(player).Take(BattleSimulator.ClassSkillCount));
            pick.skills.AddRange(CommonCandidates().Take(BattleSimulator.CommonSkillCount));
            picks.Add(pick);
        }
    }

    private void DrawFixedLoadouts()
    {
        EditorGUILayout.LabelField("指定する編成", EditorStyles.boldLabel);
        foreach (ClassPick pick in picks)
        {
            if (pick.player == null)
            {
                continue;
            }

            EditorGUILayout.LabelField(pick.player.playerName, EditorStyles.miniBoldLabel);
            DrawPickRow("固有", pick, ClassCandidates(pick.player), BattleSimulator.ClassSkillCount);
            DrawPickRow("共通", pick, CommonCandidates(), BattleSimulator.CommonSkillCount);
        }
    }

    private static void DrawPickRow(string label, ClassPick pick, List<SkillData> candidates, int limit)
    {
        int selected = candidates.Count(pick.skills.Contains);
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField($"{label} {selected}/{limit}", GUILayout.Width(70f));
        foreach (SkillData skill in candidates)
        {
            bool isOn = pick.skills.Contains(skill);
            EditorGUI.BeginDisabledGroup(!isOn && selected >= limit);
            bool next = GUILayout.Toggle(isOn, skill.skillName, "Button");
            EditorGUI.EndDisabledGroup();
            if (next != isOn)
            {
                if (next)
                {
                    pick.skills.Add(skill);
                }
                else
                {
                    pick.skills.Remove(skill);
                }
            }
        }

        EditorGUILayout.EndHorizontal();
    }

    private static List<SkillData> ClassCandidates(PlayerData player)
    {
        return player == null || player.classSkills == null
            ? new List<SkillData>()
            : player.classSkills.Where(s => s != null).Distinct().ToList();
    }

    private List<SkillData> CommonCandidates()
    {
        return commonSkills.Where(s => s != null).Distinct().ToList();
    }

    private List<(string label, SkillData[] skills)> BuildLoadouts(PlayerData player)
    {
        var result = new List<(string, SkillData[])>();
        List<SkillData> classCandidates = ClassCandidates(player);
        List<SkillData> commonCandidates = CommonCandidates();
        if (loadoutMode == LoadoutMode.Fixed)
        {
            ClassPick pick = picks.FirstOrDefault(p => p.player == player);
            if (pick == null)
            {
                return result;
            }

            SkillData[] classPart = pick.skills.Where(classCandidates.Contains).ToArray();
            SkillData[] commonPart = pick.skills.Where(commonCandidates.Contains).ToArray();
            if (classPart.Length == BattleSimulator.ClassSkillCount && commonPart.Length == BattleSimulator.CommonSkillCount)
            {
                SkillData[] skills = classPart.Concat(commonPart).ToArray();
                result.Add((MakeLabel(skills), skills));
            }

            return result;
        }

        foreach (int[] classIndices in Combinations(classCandidates.Count, BattleSimulator.ClassSkillCount))
        {
            foreach (int[] commonIndices in Combinations(commonCandidates.Count, BattleSimulator.CommonSkillCount))
            {
                // 編成は固有枠、自由枠の順に並べる（ゲーム本体と同じ）。
                SkillData[] skills = classIndices.Select(i => classCandidates[i])
                    .Concat(commonIndices.Select(i => commonCandidates[i]))
                    .ToArray();
                result.Add((MakeLabel(skills), skills));
            }
        }

        return result;
    }

    private static string MakeLabel(IEnumerable<SkillData> skills)
    {
        return string.Join("・", skills.Select(s => s.skillName));
    }

    private static IEnumerable<int[]> Combinations(int n, int k)
    {
        if (k > n || k <= 0)
        {
            yield break;
        }

        int[] indices = Enumerable.Range(0, k).ToArray();
        while (true)
        {
            yield return (int[])indices.Clone();
            int i = k - 1;
            while (i >= 0 && indices[i] == n - k + i)
            {
                i--;
            }

            if (i < 0)
            {
                yield break;
            }

            indices[i]++;
            for (int j = i + 1; j < k; j++)
            {
                indices[j] = indices[j - 1] + 1;
            }
        }
    }

    // ---- 実行 ----

    private void DrawRunButton()
    {
        List<EnemyData> targetEnemies = enemies.Where(e => e != null).ToList();
        int loadoutCount = classes.Where(c => c != null).Sum(c => BuildLoadouts(c).Count);
        long total = (long)loadoutCount * targetEnemies.Count * settings.battlesPerMatchup;
        EditorGUILayout.LabelField($"編成 {loadoutCount} 通り × 敵 {targetEnemies.Count} 体 × {settings.battlesPerMatchup} 回 = 合計 {total:N0} 戦");

        if (loadoutMode == LoadoutMode.Fixed && loadoutCount < classes.Count(c => c != null))
        {
            EditorGUILayout.HelpBox("固有2つ・共通3つがそろっていない職業は実行しません。", MessageType.Warning);
        }

        string buttonText = EditorApplication.isPlaying ? "実行" : "実行（Playモードに入ってから自動で始まります）";
        EditorGUI.BeginDisabledGroup(total == 0);
        if (GUILayout.Button(buttonText, GUILayout.Height(30f)))
        {
            RunNow(false);
        }

        EditorGUI.EndDisabledGroup();
    }

    private void RunNow(bool startedFromPlayModeHook)
    {
        if (!EditorApplication.isPlaying)
        {
            // 敵AI・部位の初期化（Awake）を動かすため、Playモード中に実行する。
            SessionState.SetBool(PendingRunKey, true);
            EditorApplication.EnterPlaymode();
            return;
        }

        List<EnemyData> targetEnemies = enemies.Where(e => e != null).ToList();
        var plans = classes.Where(c => c != null).Select(c => (player: c, loadouts: BuildLoadouts(c))).ToList();
        int total = plans.Sum(p => p.loadouts.Count) * targetEnemies.Count * settings.battlesPerMatchup;
        if (total == 0)
        {
            return;
        }

        var newReport = new Report
        {
            settingsText = $"{BattleSimulator.GetPolicyName(settings.policy)} / " +
                (loadoutMode == LoadoutMode.AllLoadouts ? "全編成" : "指定編成") +
                $" / 1組{settings.battlesPerMatchup}回 / 最大{settings.maxTurns}ターン / " +
                $"会心{settings.playerCritRate:P0}×{settings.playerCritMultiplier} / シード{(settings.seed == 0 ? "ランダム" : settings.seed.ToString())}",
            enemyNames = targetEnemies.Select(e => string.IsNullOrEmpty(e.enemyName) ? e.name : e.enemyName).ToList()
        };

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        int done = 0;
        bool cancelled = false;
        try
        {
            using (var session = new BattleSimulator.Session(settings))
            {
                foreach (var plan in plans)
                {
                    var classResult = new ClassResult { className = plan.player.playerName };
                    newReport.classes.Add(classResult);
                    foreach (var loadout in plan.loadouts)
                    {
                        var loadoutResult = new LoadoutResult { label = loadout.label };
                        classResult.loadouts.Add(loadoutResult);
                        foreach (EnemyData enemy in targetEnemies)
                        {
                            var cell = new Cell();
                            loadoutResult.cells.Add(cell);
                            for (int i = 0; i < settings.battlesPerMatchup; i++)
                            {
                                Record(cell, session.RunBattle(plan.player, loadout.skills, enemy));
                                done++;
                                if (done % ProgressInterval == 0 && EditorUtility.DisplayCancelableProgressBar(
                                    "戦闘シミュレーター",
                                    $"{plan.player.playerName}（{loadout.label}） vs {enemy.enemyName}　{done:N0} / {total:N0}",
                                    (float)done / total))
                                {
                                    cancelled = true;
                                    break;
                                }
                            }

                            if (cancelled)
                            {
                                break;
                            }
                        }

                        if (cancelled)
                        {
                            break;
                        }
                    }

                    if (cancelled)
                    {
                        break;
                    }
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            newReport.firstError = exception.Message;
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        stopwatch.Stop();
        newReport.seconds = stopwatch.Elapsed.TotalSeconds;
        newReport.cancelled = cancelled;
        newReport.totalBattles = done;
        foreach (Cell cell in newReport.classes.SelectMany(c => c.loadouts).SelectMany(l => l.cells))
        {
            newReport.totalErrors += cell.errors;
            if (string.IsNullOrEmpty(newReport.firstError))
            {
                newReport.firstError = cell.firstError;
            }
        }

        if (newReport.totalErrors > 0)
        {
            Debug.LogWarning($"戦闘シミュレーター：{newReport.totalErrors} 戦でエラーがありました。最初のエラー：{newReport.firstError}");
        }

        report = newReport;
        Repaint();
        if (startedFromPlayModeHook && stopPlayModeAfterRun)
        {
            EditorApplication.ExitPlaymode();
        }
    }

    private static void Record(Cell cell, BattleSimulator.BattleOutcome outcome)
    {
        if (!string.IsNullOrEmpty(outcome.error))
        {
            cell.errors++;
            if (string.IsNullOrEmpty(cell.firstError))
            {
                cell.firstError = outcome.error;
            }

            return;
        }

        cell.battles++;
        if (outcome.timedOut)
        {
            cell.timeouts++;
        }

        if (outcome.won)
        {
            cell.wins++;
            cell.winTurnSum += outcome.turns;
            cell.winHpRateSum += outcome.playerHpRate;
        }
    }

    // ---- 結果 ----

    private void DrawReport()
    {
        EditorGUILayout.LabelField("結果", EditorStyles.boldLabel);
        if (report == null || report.classes.Count == 0)
        {
            EditorGUILayout.HelpBox("まだ実行していません。", MessageType.None);
            return;
        }

        EditorGUILayout.LabelField(report.settingsText, EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.LabelField($"{report.totalBattles:N0} 戦 / {report.seconds:F1} 秒" + (report.cancelled ? "（途中で中止）" : string.Empty));
        if (report.totalErrors > 0 || !string.IsNullOrEmpty(report.firstError))
        {
            EditorGUILayout.HelpBox($"{report.totalErrors} 戦でエラー。最初のエラー：{report.firstError}", MessageType.Error);
        }

        DrawWinRateTable();
        EditorGUILayout.LabelField(
            "マスの値はプレイヤーの勝率。「3連戦」は、敵候補から重複なしで3体選んだときに全勝する確率の平均（各戦の開始時にHP・MPは全回復）。",
            EditorStyles.wordWrappedMiniLabel);

        showDetails = EditorGUILayout.Foldout(showDetails, "勝ったときの平均ターン数・時間切れ率", true);
        if (showDetails)
        {
            DrawDetailTable();
        }

        if (report.classes.Any(c => c.loadouts.Count > 1))
        {
            EditorGUILayout.Space(8f);
            DrawLoadoutRanking();
        }

        EditorGUILayout.Space(6f);
        if (GUILayout.Button("結果をCSVでコピー"))
        {
            EditorGUIUtility.systemCopyBuffer = BuildCsv();
            ShowNotification(new GUIContent("CSVをコピーしました"));
        }
    }

    private void DrawWinRateTable()
    {
        DrawHeaderRow(report.enemyNames.Concat(new[] { "平均", "3連戦" }));
        foreach (ClassResult classResult in report.classes)
        {
            List<Cell> totals = TotalsPerEnemy(classResult);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(classResult.className, GUILayout.Width(NameColumnWidth));
            foreach (Cell cell in totals)
            {
                DrawRateCell(cell.WinRate, FormatRate(cell.WinRate), CellTooltip(cell));
            }

            float mean = Mean(totals.Select(c => c.WinRate));
            float clear = Mean(classResult.loadouts.Select(l => l.ClearRate));
            DrawRateCell(mean, FormatRate(mean), "敵ごとの勝率の平均");
            DrawRateCell(clear, FormatRate(clear), classResult.loadouts.Count > 1 ? "編成ごとの3連戦クリア率の平均" : "3連戦クリア率");
            EditorGUILayout.EndHorizontal();
        }
    }

    private void DrawDetailTable()
    {
        DrawHeaderRow(report.enemyNames);
        foreach (ClassResult classResult in report.classes)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(classResult.className, GUILayout.Width(NameColumnWidth));
            foreach (Cell cell in TotalsPerEnemy(classResult))
            {
                string turns = float.IsNaN(cell.AverageWinTurns) ? "-" : cell.AverageWinTurns.ToString("F1");
                string text = $"{turns}T / {FormatRate(cell.TimeoutRate)}";
                GUILayout.Label(new GUIContent(text, CellTooltip(cell)), cellStyle, GUILayout.Width(CellWidth), GUILayout.Height(CellHeight));
            }

            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.LabelField("「平均ターン数（勝ったとき） / 時間切れの割合」", EditorStyles.wordWrappedMiniLabel);
    }

    private void DrawLoadoutRanking()
    {
        EditorGUILayout.LabelField("編成ごとの成績（敵全体の平均勝率の高い順）", EditorStyles.boldLabel);
        foreach (ClassResult classResult in report.classes)
        {
            if (classResult.loadouts.Count == 0)
            {
                continue;
            }

            List<LoadoutResult> ranked = classResult.loadouts.OrderByDescending(l => SortKey(l.MeanWinRate)).ToList();
            var bestPerEnemy = new List<float>();
            for (int e = 0; e < report.enemyNames.Count; e++)
            {
                bestPerEnemy.Add(classResult.loadouts
                    .Where(l => e < l.cells.Count)
                    .Select(l => l.cells[e].WinRate)
                    .Where(r => !float.IsNaN(r))
                    .DefaultIfEmpty(float.NaN)
                    .Max());
            }

            EditorGUILayout.LabelField(
                $"{classResult.className}（{classResult.loadouts.Count} 通り）　毎戦いちばん良い編成に変えた場合の3連戦クリア率：{FormatRate(ThreeBattleClearRate(bestPerEnemy))}",
                EditorStyles.miniBoldLabel);

            const int topCount = 5;
            const int bottomCount = 3;
            for (int i = 0; i < ranked.Count; i++)
            {
                bool isTop = i < topCount;
                bool isBottom = i >= ranked.Count - bottomCount && i >= topCount;
                if (!isTop && !isBottom)
                {
                    if (i == topCount)
                    {
                        EditorGUILayout.LabelField("　…", EditorStyles.miniLabel);
                    }

                    continue;
                }

                LoadoutResult loadout = ranked[i];
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"{i + 1}.", GUILayout.Width(28f));
                DrawRateCell(loadout.MeanWinRate, FormatRate(loadout.MeanWinRate), "敵全体の平均勝率");
                DrawRateCell(loadout.ClearRate, FormatRate(loadout.ClearRate), "3連戦クリア率");
                EditorGUILayout.LabelField(loadout.label, EditorStyles.wordWrappedLabel);
                EditorGUILayout.EndHorizontal();
            }
        }

        EditorGUILayout.LabelField("左のマスが平均勝率、右のマスが3連戦クリア率。", EditorStyles.wordWrappedMiniLabel);
    }

    private List<Cell> TotalsPerEnemy(ClassResult classResult)
    {
        var totals = new List<Cell>();
        for (int e = 0; e < report.enemyNames.Count; e++)
        {
            var total = new Cell();
            foreach (LoadoutResult loadout in classResult.loadouts)
            {
                if (e < loadout.cells.Count)
                {
                    total.Add(loadout.cells[e]);
                }
            }

            totals.Add(total);
        }

        return totals;
    }

    private string BuildCsv()
    {
        var csv = new StringBuilder();
        csv.AppendLine("職業,編成,敵,戦闘数,勝利,時間切れ,エラー,勝率,平均ターン(勝利時),平均残りHP率(勝利時)");
        foreach (ClassResult classResult in report.classes)
        {
            foreach (LoadoutResult loadout in classResult.loadouts)
            {
                for (int e = 0; e < loadout.cells.Count && e < report.enemyNames.Count; e++)
                {
                    Cell cell = loadout.cells[e];
                    csv.AppendLine(string.Join(",",
                        Quote(classResult.className),
                        Quote(loadout.label),
                        Quote(report.enemyNames[e]),
                        cell.battles,
                        cell.wins,
                        cell.timeouts,
                        cell.errors,
                        FormatNumber(cell.WinRate, "F4"),
                        FormatNumber(cell.AverageWinTurns, "F2"),
                        FormatNumber(cell.AverageWinHpRate, "F4")));
                }
            }
        }

        return csv.ToString();
    }

    // ---- 表示の部品 ----

    private void EnsureStyles()
    {
        if (cellStyle == null)
        {
            cellStyle = new GUIStyle(EditorStyles.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold
            };
            cellStyle.normal.textColor = new Color(0.08f, 0.08f, 0.08f);
        }

        if (headerStyle == null)
        {
            headerStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.LowerCenter,
                wordWrap = true
            };
        }
    }

    private void DrawHeaderRow(IEnumerable<string> names)
    {
        EditorGUILayout.BeginHorizontal();
        GUILayout.Space(NameColumnWidth + 4f);
        foreach (string name in names)
        {
            GUILayout.Label(name, headerStyle, GUILayout.Width(CellWidth), GUILayout.Height(30f));
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawRateCell(float rate, string text, string tooltip)
    {
        Rect rect = GUILayoutUtility.GetRect(CellWidth, CellHeight, GUILayout.Width(CellWidth), GUILayout.Height(CellHeight));
        rect.width -= 2f;
        EditorGUI.DrawRect(rect, RateColor(rate));
        GUI.Label(rect, new GUIContent(text, tooltip), cellStyle);
    }

    private static Color RateColor(float rate)
    {
        if (float.IsNaN(rate))
        {
            return new Color(0.55f, 0.55f, 0.55f, 0.6f);
        }

        var low = new Color(0.90f, 0.45f, 0.42f);
        var middle = new Color(0.95f, 0.82f, 0.45f);
        var high = new Color(0.50f, 0.82f, 0.55f);
        return rate < 0.5f
            ? Color.Lerp(low, middle, rate * 2f)
            : Color.Lerp(middle, high, (rate - 0.5f) * 2f);
    }

    private static string CellTooltip(Cell cell)
    {
        string turns = float.IsNaN(cell.AverageWinTurns) ? "-" : cell.AverageWinTurns.ToString("F1");
        string hp = FormatRate(cell.AverageWinHpRate);
        string tooltip = $"勝利 {cell.wins} / {cell.battles} 戦、時間切れ {cell.timeouts}\n勝ったときの平均 {turns} ターン、残りHP {hp}";
        return cell.errors > 0 ? tooltip + $"\nエラー {cell.errors} 戦：{cell.firstError}" : tooltip;
    }

    private static string FormatRate(float rate)
    {
        return float.IsNaN(rate) ? "-" : (rate * 100f).ToString("F0") + "%";
    }

    private static string FormatNumber(float value, string format)
    {
        return float.IsNaN(value) ? string.Empty : value.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Quote(string value)
    {
        return "\"" + (value ?? string.Empty).Replace("\"", "\"\"") + "\"";
    }

    private static float SortKey(float value)
    {
        return float.IsNaN(value) ? -1f : value;
    }

    private static float Mean(IEnumerable<float> values)
    {
        List<float> valid = values.Where(v => !float.IsNaN(v)).ToList();
        return valid.Count > 0 ? valid.Average() : float.NaN;
    }

    // 重複なしで3体を選ぶ全組み合わせについて、3連勝する確率の平均を求める。
    private static float ThreeBattleClearRate(List<float> winRates)
    {
        int n = winRates.Count;
        if (n < 3 || winRates.Any(float.IsNaN))
        {
            return float.NaN;
        }

        double sum = 0d;
        int count = 0;
        for (int a = 0; a < n; a++)
        {
            for (int b = a + 1; b < n; b++)
            {
                for (int c = b + 1; c < n; c++)
                {
                    sum += (double)winRates[a] * winRates[b] * winRates[c];
                    count++;
                }
            }
        }

        return (float)(sum / count);
    }
}
