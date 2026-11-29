#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

// デバッグ用の戦闘シミュレーター。ビルドには含まれない。
// ダメージ計算・スキル実行・敵AI・部位破壊はゲーム本体の処理をそのまま呼び出し、
// BattleManager の戦闘の流れ（ターン進行・予告・構え・妨害・カウンター）だけを演出なしで写している。
// BattleManager の流れを変えたときは、Battle クラスも合わせて直すこと。
public static class BattleSimulator
{
    // Editor 側からは internal の BossRushRunState が見えないため、ここから公開する
    public const int ClassSkillCount = BossRushRunState.ClassSkillCount;
    public const int CommonSkillCount = BossRushRunState.CommonSkillCount;

    public enum PlayerPolicy
    {
        Standard,
        NormalAttackOnly,
        Random
    }

    [Serializable]
    public sealed class Settings
    {
        public PlayerPolicy policy = PlayerPolicy.Standard;
        [Min(1)] public int battlesPerMatchup = 100;
        [Min(1)] public int maxTurns = 60;
        // 0 のときは毎回ちがう乱数で実行する
        public int seed = 0;
        public float playerCritRate = 0.02f;
        public float playerCritMultiplier = 2f;
        public float playerBaseAccuracy = 1f;
        public float enemyBaseAccuracy = 1f;
    }

    public struct BattleOutcome
    {
        public bool won;
        public bool timedOut;
        public int turns;
        public float playerHpRate;
        public string error;
    }

    public static string GetPolicyName(PlayerPolicy policy)
    {
        switch (policy)
        {
            case PlayerPolicy.Standard:
                return "標準AI";
            case PlayerPolicy.NormalAttackOnly:
                return "通常攻撃のみ";
            case PlayerPolicy.Random:
                return "ランダム行動";
            default:
                return policy.ToString();
        }
    }

    // 1回の実行の間だけ、乱数・ログ・作業用オブジェクトを用意して、終わったら元に戻す
    public sealed class Session : IDisposable
    {
        private readonly Settings settings;
        private readonly GameObject host;
        private readonly EnemyAI enemyAI;
        private readonly UnityEngine.Random.State savedRandomState;
        private readonly LogType savedLogFilter;

        public Session(Settings settings)
        {
            if (!Application.isPlaying)
            {
                throw new InvalidOperationException("戦闘シミュレーターはPlayモード中に実行してください。");
            }

            this.settings = settings ?? new Settings();
            savedRandomState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(this.settings.seed != 0 ? this.settings.seed : Environment.TickCount);

            // 部位HPなどの通常ログが1戦ごとに大量に出るため、実行中は警告とエラーだけにする
            savedLogFilter = Debug.unityLogger.filterLogType;
            Debug.unityLogger.filterLogType = LogType.Warning;

            host = new GameObject("[BattleSimulator]")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            enemyAI = host.AddComponent<EnemyAI>();
        }

        public BattleOutcome RunBattle(PlayerData playerData, IReadOnlyList<SkillData> skills, EnemyData enemyData)
        {
            GameObject playerObject = null;
            GameObject enemyObject = null;
            try
            {
                if (playerData == null || enemyData == null)
                {
                    return new BattleOutcome { error = "職業データまたは敵データが空です。" };
                }

                if (enemyData.prefab == null)
                {
                    return new BattleOutcome { error = $"敵データ「{enemyData.name}」にPrefabが設定されていません。" };
                }

                playerObject = new GameObject("[SimPlayer]")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                PlayerManager player = playerObject.AddComponent<PlayerManager>();
                player.critRate = settings.playerCritRate;
                player.critMultiplier = settings.playerCritMultiplier;
                player.Setup(playerData, skills);

                enemyObject = UnityEngine.Object.Instantiate(enemyData.prefab, new Vector3(0f, -10000f, 0f), Quaternion.identity);
                enemyObject.hideFlags = HideFlags.HideAndDontSave;
                EnemyManager enemy = enemyObject.GetComponent<EnemyManager>();
                if (enemy == null)
                {
                    return new BattleOutcome { error = $"敵データ「{enemyData.name}」のPrefabに EnemyManager がありません。" };
                }

                enemy.Setup(enemyData);
                enemyAI.ResetBattleState();
                var battle = new Battle(player, enemy, enemyAI, settings);
                return battle.Run();
            }
            catch (Exception exception)
            {
                return new BattleOutcome { error = exception.GetType().Name + ": " + exception.Message };
            }
            finally
            {
                DestroyBattleObjects(playerObject, enemyObject);
            }
        }

        private static void DestroyBattleObjects(GameObject playerObject, GameObject enemyObject)
        {
            if (enemyObject != null)
            {
                // BodyPart が部位の枠線用に作るマテリアルは、オブジェクトを消しても残るため個別に消す
                foreach (LineRenderer line in enemyObject.GetComponentsInChildren<LineRenderer>(true))
                {
                    if (line.gameObject.name == "ColliderView" && line.sharedMaterial != null)
                    {
                        UnityEngine.Object.DestroyImmediate(line.sharedMaterial);
                    }
                }

                UnityEngine.Object.DestroyImmediate(enemyObject);
            }

            if (playerObject != null)
            {
                UnityEngine.Object.DestroyImmediate(playerObject);
            }
        }

        public void Dispose()
        {
            if (host != null)
            {
                UnityEngine.Object.DestroyImmediate(host);
            }

            Debug.unityLogger.filterLogType = savedLogFilter;
            UnityEngine.Random.state = savedRandomState;
        }
    }

    private struct PlayerAction
    {
        public SkillData skill;
        public BodyPart part;
    }

    private sealed class Battle
    {
        // BattleManager と同じ値
        private const int BossHeavyChargeTurns = 2;
        private const int SingleTurnCharge = 1;

        // 標準AIの判断基準
        private const float HealHpRate = 0.35f;
        private const float FrenzyMinHpRate = 0.6f;
        private const float WarCryHpRate = 0.7f;
        private const float BloodPriceMinHpRateAfterCost = 0.4f;
        private const float CounterReflectRate = 1.7f;

        private struct EnemyActionPlan
        {
            public SkillData skill;
            public bool isReady;
            public bool isInterrupted;
            public bool isTelegraphed;
            public int remainingChargeTurns;
        }

        private readonly PlayerManager player;
        private readonly EnemyManager enemy;
        private readonly EnemyPartsController enemyParts;
        private readonly BodyPart[] bodyParts;
        private readonly EnemyAI enemyAI;
        private readonly Settings settings;
        private readonly SkillCooldowns playerCooldowns;
        private EnemyActionPlan plan;
        private int turns;

        public Battle(PlayerManager player, EnemyManager enemy, EnemyAI enemyAI, Settings settings)
        {
            this.player = player;
            this.enemy = enemy;
            this.enemyAI = enemyAI;
            this.settings = settings;
            playerCooldowns = player.GetComponent<SkillCooldowns>();
            // Editor では見つからない GetComponent が null 扱いのオブジェクトを返すため、?? ではなく == で確かめる
            enemyParts = enemy.GetComponent<EnemyPartsController>();
            if (enemyParts == null)
            {
                enemyParts = enemy.GetComponentInChildren<EnemyPartsController>();
            }
            bodyParts = enemy.GetComponentsInChildren<BodyPart>();

            // BattleManager.Setup と同じく、タンク系の敵にはクールダウンを持たせる
            if (enemy.data != null && enemy.data.role == EnemyRole.Tank &&
                (enemy.data.enemyType == EnemyType.Normal || enemy.data.enemyType == EnemyType.Boss) &&
                enemy.GetComponent<SkillCooldowns>() == null)
            {
                enemy.gameObject.AddComponent<SkillCooldowns>();
            }

            enemy.ClearCounter();
        }

        private bool CombatantsAlive => player.IsAlive && enemy.IsAlive;

        public BattleOutcome Run()
        {
            if (enemyParts == null || bodyParts.Length == 0)
            {
                return new BattleOutcome { error = $"敵「{enemy.name}」に攻撃できる部位がありません。" };
            }

            // BattleManager.BattleLoop と同じ順番で進める
            while (CombatantsAlive && turns < settings.maxTurns)
            {
                turns++;
                player.BattleEffects.BeginPlayerTurn();
                int playerActionCount = enemy.GetPlayerActionCount();
                if (playerCooldowns != null)
                {
                    playerCooldowns.Tick();
                }

                PrepareEnemyAction();
                for (int i = 0; i < playerActionCount && CombatantsAlive; i++)
                {
                    PlayerAct(i == 0);
                    if (CombatantsAlive)
                    {
                        // 最初の行動で脚を破壊した場合は、このターンから追加行動になる
                        playerActionCount = enemy.GetPlayerActionCount();
                    }
                }

                if (!CombatantsAlive)
                {
                    break;
                }

                player.BattleEffects.EndPlayerTurn();
                enemy.BattleEffects.EndPlayerTurn();
                enemy.ClearCounter();
                EnemyAct();
                player.BattleEffects.EndEnemyAction();
            }

            return new BattleOutcome
            {
                won = player.IsAlive && !enemy.IsAlive,
                timedOut = CombatantsAlive,
                turns = turns,
                playerHpRate = player.maxHp > 0 ? Mathf.Clamp01((float)player.hp / player.maxHp) : 0f
            };
        }

        // ---- プレイヤーの行動（BattleManager.PlayerActByTap / OnSkillSelected / OnBodyPartTapped） ----

        private void PlayerAct(bool isFirstActionOfTurn)
        {
            if (isFirstActionOfTurn)
            {
                player.TickPoisonDamage();
                if (!CombatantsAlive)
                {
                    return;
                }
            }

            if (isFirstActionOfTurn && HasPlannedTelegraph())
            {
                // 予告メッセージを見た扱いにする
                plan.isTelegraphed = true;
            }

            PlayerAction action = ChooseAction();
            if (action.skill != null && action.skill.targetType == TargetType.Self)
            {
                if (SkillUseRules.CanUse(player, player, action.skill, out _))
                {
                    var result = SkillExecutor.Execute(player, player, action.skill);
                    if (result.executed)
                    {
                        return;
                    }
                }

                // 使えなかったときは、ゲームでは選び直しになるため通常攻撃に切り替える
                action = new PlayerAction { part = ChoosePart(null) };
            }

            if (action.part == null)
            {
                action.part = ChoosePart(action.skill);
            }

            if (action.skill != null && !CanUseAttackSkill(action.skill))
            {
                action.skill = null;
            }

            Attack(action.part, action.skill);
        }

        private void Attack(BodyPart part, SkillData skill)
        {
            AttackContext ctx;
            if (skill != null && SkillUseRules.TryPay(player, enemy, skill, out _))
            {
                ctx = CreateSkillAttackContext(skill);
                if (playerCooldowns != null)
                {
                    playerCooldowns.StartCooldown(skill);
                }
            }
            else
            {
                ctx = CreateNormalAttackContext();
            }

            SkillExecutor.PreparePlayerAttack(player, ref ctx);
            float accuracy = ctx.sourceSkill != null ? ctx.sourceSkill.accuracy : settings.playerBaseAccuracy;
            if (!DamageRule.RollHit(accuracy, enemy.evasionRate, ctx.accuracyBonus))
            {
                return;
            }

            bool wasBroken = part.IsBroken;
            int hpBefore = enemy.hp;
            enemyParts.SetSelectedPart(part);
            enemyParts.ApplyAttack(ctx);

            bool justBroken = !wasBroken && part.IsBroken;
            if (justBroken)
            {
                player.BattleEffects.LearnTechnique(player.Role, part);
            }

            TryInterruptEnemyAction(part, justBroken);
            TryApplyStatusEffect(ctx);

            // 反射は実際に減った本体HPを基準にし、ガードの対象外
            int reflectedDamage = enemy.GetCounterDamage(Mathf.Max(0, hpBefore - enemy.hp));
            if (reflectedDamage > 0)
            {
                player.TakeDamageRaw(reflectedDamage);
            }
        }

        private AttackContext CreateNormalAttackContext()
        {
            int normalDamage = CalculateDamage(null);
            int finalDamage = DamageRule.RollCrit(normalDamage, player.critRate, player.critMultiplier);
            return new AttackContext
            {
                baseDamage = finalDamage,
                mainDamageRate = 1f,
                partDamageRate = 1f,
                canApplyStatus = false,
                sourceSkill = null,
                isCritical = finalDamage > normalDamage
            };
        }

        private AttackContext CreateSkillAttackContext(SkillData skill)
        {
            int skillDamage = CalculateDamage(skill);
            int finalDamage = skillDamage;
            if (skill.canCrit)
            {
                finalDamage = DamageRule.RollCrit(skillDamage, Mathf.Clamp01(player.critRate + skill.critBonus), player.critMultiplier);
            }

            return new AttackContext
            {
                baseDamage = finalDamage,
                mainDamageRate = skill.mainDamageRate,
                partDamageRate = skill.partDamageRate,
                canApplyStatus = skill.statusEffect != null,
                sourceSkill = skill,
                isCritical = finalDamage > skillDamage
            };
        }

        private int CalculateDamage(SkillData skill)
        {
            if (skill == null)
            {
                return DamageRule.CalcNormalAttack(player.at, enemy.def);
            }

            if (skill.skillType == SkillType.Magic)
            {
                return DamageRule.CalcMagic(player.mag, enemy.mdef, skill.power);
            }

            return DamageRule.CalcPhysical(player.at, enemy.def, skill.power);
        }

        private void TryApplyStatusEffect(AttackContext ctx)
        {
            if (ctx.sourceSkill == null || ctx.sourceSkill.statusEffect == null || !enemy.IsAlive)
            {
                return;
            }

            if (UnityEngine.Random.value > ctx.sourceSkill.applyChance)
            {
                return;
            }

            StatusEffectData effect = ctx.sourceSkill.statusEffect;
            switch (effect.type)
            {
                case StatusEffectType.Burn:
                    enemy.ApplyBurn(effect);
                    break;
                case StatusEffectType.Frozen:
                    enemy.ApplyFrozen(effect);
                    break;
            }
        }

        // ---- 敵の行動（BattleManager.PrepareEnemyAction / EnemyActCore） ----

        private void PrepareEnemyAction()
        {
            // 構え中の技を保持し、次のプレイヤーターンで同じ技を予告し直す
            if (plan.isReady && plan.remainingChargeTurns > 0)
            {
                plan.isTelegraphed = false;
                return;
            }

            plan = default;
            if (UsesBossHeavyAttack())
            {
                SkillData heavyAttack = enemyAI.TakePendingBossHeavyAttack(enemy);
                if (heavyAttack != null)
                {
                    StartEnemyCharge(heavyAttack, BossHeavyChargeTurns);
                }

                return;
            }

            if (!UsesEnemyActionPlan())
            {
                return;
            }

            plan = new EnemyActionPlan
            {
                // 敵のクールダウンが1ターン進んだ後に使用できる技を予告する
                skill = enemyAI.ChooseSkill(enemy, 1),
                isReady = true
            };
        }

        private void EnemyAct()
        {
            if (!CombatantsAlive)
            {
                return;
            }

            enemy.TickDefenseBuff();
            enemy.TickMagicDefenseBuff();
            enemy.TickFrozen();
            SkillCooldowns cooldowns = enemy.GetComponent<SkillCooldowns>();
            if (cooldowns != null)
            {
                cooldowns.Tick();
            }

            enemy.TickBurnDamage();
            if (!CombatantsAlive)
            {
                return;
            }

            bool isChargedAction = UsesChargedAttack() && plan.isReady && plan.remainingChargeTurns > 0 &&
                plan.skill == enemy.data.AnnouncementSkillName;
            bool isBossHeavyAction = isChargedAction && UsesBossHeavyAttack();
            if (isChargedAction && !plan.isTelegraphed)
            {
                plan = default;
                return;
            }

            if (isChargedAction && !plan.isInterrupted &&
                !(isBossHeavyAction && TankBossRoleAction.GetSealedSkills(enemy).Contains(plan.skill)) &&
                plan.remainingChargeTurns > 1)
            {
                plan.remainingChargeTurns--;
                plan.isTelegraphed = false;
                return;
            }

            SkillData skill;
            bool isInterrupted;
            if (plan.isReady)
            {
                skill = plan.skill;
                isInterrupted = plan.isInterrupted;
                plan = default;
            }
            else
            {
                isInterrupted = false;
                if (UsesEnemyActionPlan())
                {
                    return;
                }

                skill = enemyAI.ChooseSkill(enemy, 0, player, UsesBossHeavyAttack());
                if ((UsesEliteCharge() || ExpansionEnemyAction.UsesCharge(enemy)) && skill != null &&
                    skill == enemy.data.AnnouncementSkillName)
                {
                    StartEnemyCharge(skill, SingleTurnCharge);
                }

                if ((UsesBossHeavyAttack() && enemyAI.PendingBossHeavyAttack != null) ||
                    ((UsesEliteCharge() || ExpansionEnemyAction.UsesCharge(enemy)) && plan.isReady))
                {
                    // 構えただけでこのターンは終わる
                    return;
                }
            }

            if (isBossHeavyAction && TankBossRoleAction.GetSealedSkills(enemy).Contains(skill))
            {
                isInterrupted = true;
            }

            if (ExpansionEnemyAction.IsSealed(enemy, skill))
            {
                isInterrupted = true;
            }

            if (isInterrupted)
            {
                return;
            }

            if (skill == null)
            {
                float physicalMultiplier = enemy.BattleEffects.ConsumePhysicalMultiplier();
                float finalAccuracy = Mathf.Clamp01(settings.enemyBaseAccuracy - enemy.GetAccuracyPenalty());
                if (!DamageRule.RollHit(finalAccuracy, 0f))
                {
                    return;
                }

                int normalDamage = DamageRule.CalcNormalAttack(enemy.at, player.def);
                normalDamage = Mathf.RoundToInt(normalDamage * physicalMultiplier);
                player.TakeDirectDamage(normalDamage);
                return;
            }

            UnitBase target = skill.targetType == TargetType.Self ? (UnitBase)enemy : player;
            SkillExecutor.Execute(enemy, target, skill, 0f);
        }

        private void StartEnemyCharge(SkillData skill, int playerTurns)
        {
            plan = new EnemyActionPlan
            {
                skill = skill,
                isReady = true,
                remainingChargeTurns = playerTurns
            };
        }

        private bool HasPlannedTelegraph()
        {
            return plan.isReady && enemy.data != null && plan.skill != null && plan.skill == enemy.data.AnnouncementSkillName;
        }

        private void TryInterruptEnemyAction(BodyPart part, bool justBroken)
        {
            // 破壊済みの手を再攻撃しても妨害を繰り返せない
            if (!justBroken ||
                part == null ||
                part.partType != PartType.Hand ||
                !(UsesEnemyActionPlan() || (UsesChargedAttack() && plan.isTelegraphed)) ||
                !HasPlannedTelegraph() ||
                !enemy.IsAlive ||
                plan.isInterrupted)
            {
                return;
            }

            plan.isInterrupted = true;
        }

        private bool UsesEnemyActionPlan()
        {
            return enemy.data != null && enemy.data.enemyType == EnemyType.Normal &&
                enemy.data.role == EnemyRole.Attacker && enemy.data.AnnouncementSkillName != null;
        }

        private bool UsesBossHeavyAttack()
        {
            return enemy.data != null &&
                enemy.data.enemyType == EnemyType.Boss &&
                enemy.data.role == EnemyRole.Tank &&
                enemy.data.AnnouncementSkillName != null &&
                enemy.data.AnnouncementSkillName.skillType == SkillType.Physical;
        }

        private bool UsesEliteCharge()
        {
            return enemy.data != null &&
                enemy.data.enemyType == EnemyType.Reinforced &&
                enemy.data.role == EnemyRole.Attacker &&
                enemy.data.AnnouncementSkillName != null;
        }

        private bool UsesChargedAttack()
        {
            return UsesBossHeavyAttack() || UsesEliteCharge() || ExpansionEnemyAction.UsesCharge(enemy);
        }

        // ---- プレイヤーの判断（シミュレーター独自） ----

        private PlayerAction ChooseAction()
        {
            switch (settings.policy)
            {
                case PlayerPolicy.NormalAttackOnly:
                    return new PlayerAction { part = ChoosePart(null) };
                case PlayerPolicy.Random:
                    return ChooseRandomAction();
                default:
                    return ChooseStandardAction();
            }
        }

        private PlayerAction ChooseRandomAction()
        {
            var options = new List<SkillData> { null };
            foreach (SkillData skill in player.Skills)
            {
                if (skill == null)
                {
                    continue;
                }

                bool usable = skill.targetType == TargetType.Self
                    ? SkillUseRules.CanUse(player, player, skill, out _)
                    : CanUseAttackSkill(skill);
                if (usable)
                {
                    options.Add(skill);
                }
            }

            SkillData chosen = options[UnityEngine.Random.Range(0, options.Count)];
            BodyPart part = chosen != null && chosen.targetType == TargetType.Self
                ? null
                : bodyParts[UnityEngine.Random.Range(0, bodyParts.Length)];
            return new PlayerAction { skill = chosen, part = part };
        }

        private PlayerAction ChooseStandardAction()
        {
            var selfSkills = new List<SkillData>();
            var attackSkills = new List<SkillData>();
            foreach (SkillData skill in player.Skills)
            {
                if (skill == null)
                {
                    continue;
                }

                if (skill.targetType == TargetType.Self)
                {
                    if (SkillUseRules.CanUse(player, player, skill, out _))
                    {
                        selfSkills.Add(skill);
                    }
                }
                else if (CanUseAttackSkill(skill))
                {
                    attackSkills.Add(skill);
                }
            }

            float hpRate = player.maxHp > 0 ? (float)player.hp / player.maxHp : 0f;
            bool telegraphed = HasPlannedTelegraph() && plan.isTelegraphed && !plan.isInterrupted;
            BodyPart unbrokenHand = FindUnbrokenPart(PartType.Hand);
            bool unstoppableHit = telegraphed && unbrokenHand == null && UsesChargedAttack() && plan.remainingChargeTurns <= 1;

            // 1. 毒は解毒する
            SkillData antidote = selfSkills.Find(s => s.id == SkillId.Common_Antidote);
            if (player.IsPoisoned && antidote != null)
            {
                return new PlayerAction { skill = antidote };
            }

            // 2. HPが少ないときは回復する（回復量の多い順）
            if (hpRate <= HealHpRate)
            {
                SkillData heal = selfSkills.Find(s => s.id == SkillId.Berserker_WarCry)
                    ?? selfSkills.Find(s => s.id == SkillId.Common_FirstAid)
                    ?? selfSkills.Find(s => s.skillType == SkillType.Heal);
                if (heal != null)
                {
                    return new PlayerAction { skill = heal };
                }
            }

            // 3. 予告された技は、壊れていない手を壊して妨害を狙う
            if (telegraphed && unbrokenHand != null)
            {
                return new PlayerAction { skill = ChooseBestAttack(attackSkills, unbrokenHand, true), part = unbrokenHand };
            }

            // 4. 妨害できない大技が次に来るときは守る
            SkillData guard = selfSkills.Find(s => s.id == SkillId.Common_Guard);
            if (unstoppableHit && guard != null)
            {
                return new PlayerAction { skill = guard };
            }

            // 5. 強化スキル
            SkillData frenzy = selfSkills.Find(s => s.id == SkillId.Berserker_Frenzy);
            if (frenzy != null && !player.BattleEffects.IsFrenzied && hpRate >= FrenzyMinHpRate && !unstoppableHit)
            {
                return new PlayerAction { skill = frenzy };
            }

            SkillData warCry = selfSkills.Find(s => s.id == SkillId.Berserker_WarCry);
            if (warCry != null && player.BattleEffects.EmpoweredAttacks == 0 && hpRate <= WarCryHpRate)
            {
                return new PlayerAction { skill = warCry };
            }

            // 6. MPが足りず攻撃スキルを使えないときはMPを回復する
            SkillData manaCharge = selfSkills.Find(s => s.skillType == SkillType.RecoverMp);
            if (manaCharge != null && player.mp < player.maxMp && player.mp < CheapestAttackMpCost())
            {
                return new PlayerAction { skill = manaCharge };
            }

            // 7. カウンター中は反射で倒れないよう、本体ダメージの小さい攻撃にする
            if (enemy.GetCounterDamage(1) > 0)
            {
                SkillData aim = selfSkills.Find(s => s.id == SkillId.Common_Aim);
                if (aim != null && !player.BattleEffects.IsAiming)
                {
                    return new PlayerAction { skill = aim };
                }

                return ChooseSafeAttackDuringCounter(attackSkills);
            }

            // 8. 部位破壊と本体ダメージの両方を見て、いちばん効果の高い攻撃を選ぶ
            return ChooseBestAttackOnAnyPart(attackSkills);
        }

        private PlayerAction ChooseBestAttackOnAnyPart(List<SkillData> attackSkills)
        {
            PlayerAction best = new PlayerAction { part = ChoosePart(null) };
            float bestScore = float.MinValue;
            foreach (BodyPart part in bodyParts)
            {
                float weight = PartBreakWeight(part);
                foreach (SkillData skill in WithNormalAttack(attackSkills))
                {
                    if (!IsWorthHpCost(skill))
                    {
                        continue;
                    }

                    EstimateDamage(skill, part, out float mainDamage, out float partDamage);
                    float score = mainDamage + partDamage * weight;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = new PlayerAction { skill = skill, part = part };
                    }
                }
            }

            return best;
        }

        private SkillData ChooseBestAttack(List<SkillData> attackSkills, BodyPart part, bool preferPartDamage)
        {
            SkillData best = null;
            float bestScore = float.MinValue;
            foreach (SkillData skill in WithNormalAttack(attackSkills))
            {
                if (!IsWorthHpCost(skill))
                {
                    continue;
                }

                EstimateDamage(skill, part, out float mainDamage, out float partDamage);
                float score = preferPartDamage ? partDamage * 10f + mainDamage : mainDamage + partDamage;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = skill;
                }
            }

            return best;
        }

        private PlayerAction ChooseSafeAttackDuringCounter(List<SkillData> attackSkills)
        {
            BodyPart part = ChoosePart(null);
            PlayerAction best = new PlayerAction { part = part };
            float bestScore = float.MinValue;
            foreach (SkillData skill in WithNormalAttack(attackSkills))
            {
                EstimateDamage(skill, part, out float mainDamage, out float partDamage);
                // 反射で倒れる攻撃は避け、残りは本体ダメージが小さく部位ダメージが大きいものを選ぶ
                if (mainDamage * CounterReflectRate >= player.hp && mainDamage < enemy.hp)
                {
                    continue;
                }

                float score = partDamage - mainDamage * CounterReflectRate;
                if (mainDamage >= enemy.hp)
                {
                    score = float.MaxValue;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = new PlayerAction { skill = skill, part = part };
                }
            }

            return best;
        }

        private IEnumerable<SkillData> WithNormalAttack(List<SkillData> attackSkills)
        {
            yield return null;
            foreach (SkillData skill in attackSkills)
            {
                yield return skill;
            }
        }

        private bool IsWorthHpCost(SkillData skill)
        {
            if (skill == null)
            {
                return true;
            }

            int hpCost = SkillUseRules.HpCost(player, skill);
            return hpCost <= 0 || player.hp - hpCost >= player.maxHp * BloodPriceMinHpRateAfterCost;
        }

        private void EstimateDamage(SkillData skill, BodyPart part, out float mainDamage, out float partDamage)
        {
            SkillType attackType = skill != null ? skill.skillType : SkillType.Physical;
            float multiplier = enemy.data != null ? enemy.data.GetPartDamageMultiplier(part.partType, attackType) : 1f;
            float accuracy = skill != null ? skill.accuracy : settings.playerBaseAccuracy;
            float hitChance = DamageRule.CalcHitChance(accuracy, enemy.evasionRate);
            float baseDamage = CalculateDamage(skill) * multiplier * hitChance;
            mainDamage = baseDamage * (skill != null ? skill.mainDamageRate : 1f);
            partDamage = part.canBreak && !part.IsBroken
                ? baseDamage * (skill != null ? skill.partDamageRate : 1f)
                : 0f;
        }

        private int CheapestAttackMpCost()
        {
            int cheapest = int.MaxValue;
            foreach (SkillData skill in player.Skills)
            {
                if (skill != null && skill.targetType != TargetType.Self && SkillUseRules.IsDirectAttack(skill))
                {
                    cheapest = Mathf.Min(cheapest, SkillUseRules.MpCost(player, skill));
                }
            }

            return cheapest == int.MaxValue ? 0 : cheapest;
        }

        private bool CanUseAttackSkill(SkillData skill)
        {
            return skill != null &&
                skill.targetType != TargetType.Self &&
                SkillUseRules.IsDirectAttack(skill) &&
                skill.canTargetPart &&
                SkillUseRules.CanUse(player, enemy, skill, out _);
        }

        // 壊れていない部位を 脚 → 顔 → 手 の順に狙い、全部壊れたら倍率の高い部位を狙う
        private BodyPart ChoosePart(SkillData skill)
        {
            BodyPart unbrokenHand = FindUnbrokenPart(PartType.Hand);
            if (HasPlannedTelegraph() && plan.isTelegraphed && !plan.isInterrupted && unbrokenHand != null)
            {
                return unbrokenHand;
            }

            BodyPart target = FindUnbrokenPart(PartType.Leg) ?? FindUnbrokenPart(PartType.Face) ?? unbrokenHand;
            if (target != null)
            {
                return target;
            }

            SkillType attackType = skill != null ? skill.skillType : SkillType.Physical;
            BodyPart best = bodyParts[0];
            float bestMultiplier = float.MinValue;
            foreach (BodyPart part in bodyParts)
            {
                float multiplier = enemy.data != null ? enemy.data.GetPartDamageMultiplier(part.partType, attackType) : 1f;
                if (multiplier > bestMultiplier)
                {
                    bestMultiplier = multiplier;
                    best = part;
                }
            }

            return best;
        }

        private BodyPart FindUnbrokenPart(PartType partType)
        {
            foreach (BodyPart part in bodyParts)
            {
                if (part.partType == partType && part.canBreak && !part.IsBroken)
                {
                    return part;
                }
            }

            return null;
        }

        private static float PartBreakWeight(BodyPart part)
        {
            if (!part.canBreak || part.IsBroken)
            {
                return 0f;
            }

            switch (part.partType)
            {
                case PartType.Leg:
                    return 1.5f;
                case PartType.Face:
                    return 1.3f;
                case PartType.Hand:
                    return 1.1f;
                default:
                    return 1f;
            }
        }
    }
}
#endif
