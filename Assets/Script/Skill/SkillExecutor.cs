using UnityEngine;

public static class SkillExecutor
{
    private const float DefaultCriticalRate = 0.03f;
    private const float CriticalDamageMultiplier = 1.5f;

    public struct Result
    {
        public bool executed;
        public bool hit;
        public bool crit;
        public int value;
        public string message;
    }

    public static Result Execute(UnitBase attacker, UnitBase target, SkillData skill, float targetEvasion = 0f)
    {
        var result = new Result
        {
            executed = false,
            hit = false,
            crit = false,
            value = 0,
            message = ""
        };
        if (attacker == null || target == null || skill == null)
        {
            return result;
        }

        if (skill.skillType == SkillType.Counter &&
            (target is not EnemyManager counterTarget || counterTarget != attacker || !counterTarget.CanActivateCounter))
        {
            result.message = "今はカウンターを使えない！";
            return result;
        }

        if (!SkillUseRules.TryPay(attacker, target, skill, out string useError))
        {
            result.message = useError;
            return result;
        }

        // クールダウン中かどうかは TryPay（CanUse）で確認済み
        var cooldowns = attacker.GetComponent<SkillCooldowns>();

        result.executed = true;
        if (ExecuteSelfEffects(attacker, skill, ref result))
        {
            cooldowns?.StartCooldown(skill);
            return result;
        }

        // 血気は物理攻撃の試行で消費するため、命中判定より先に倍率を確定する
        float attackMultiplier = skill.skillType == SkillType.Physical && attacker is EnemyManager boostedEnemy
            ? boostedEnemy.BattleEffects.ConsumePhysicalMultiplier()
            : 1f;
        bool needHitCheck = (skill.skillType == SkillType.Physical || skill.skillType == SkillType.Magic ||
            skill.skillType == SkillType.Debuff);
        if (!needHitCheck || DamageRule.RollHit(skill.accuracy, targetEvasion))
        {
            result.hit = true;
        }
        else
        {
            result.hit = false;
            result.message = $"{attacker.name}の{skill.skillName}！\nしかし外れた！";
            if (cooldowns != null)
            {
                cooldowns.StartCooldown(skill);
            }

            return result;
        }

        switch (skill.skillType)
        {
            case SkillType.Counter:
                ((EnemyManager)target).ActivateCounter();
                result.message = $"{attacker.name}はカウンターを構えた！\n次のプレイヤーターン終了までダメージを反射する。";
                break;
            case SkillType.Physical:
            {
                int baseDamage = DamageRule.CalcPhysical(attacker.at, target.def, skill.power);
                if (skill.canCrit)
                {
                    float rate = Mathf.Clamp01(DefaultCriticalRate + skill.critBonus);
                    int criticalDamage = DamageRule.RollCrit(baseDamage, rate, CriticalDamageMultiplier, 1);
                    result.crit = criticalDamage != baseDamage;
                    baseDamage = criticalDamage;
                }

                baseDamage = Mathf.Max(1, Mathf.RoundToInt(baseDamage * attackMultiplier));
                result.value = target is PlayerManager physicalTarget
                    ? physicalTarget.TakeDirectDamage(baseDamage)
                    : target.TakeDamageRaw(baseDamage, false);
                result.message = $"{attacker.name}の{skill.skillName}！\n{result.value}ダメージ！";
                break;
            }

            case SkillType.Magic:
            {
                int baseDamage = DamageRule.CalcMagic(attacker.mag, target.mdef, skill.power);
                if (skill.canCrit)
                {
                    float rate = Mathf.Clamp01(DefaultCriticalRate + skill.critBonus);
                    int criticalDamage = DamageRule.RollCrit(baseDamage, rate, CriticalDamageMultiplier, 1);
                    result.crit = criticalDamage != baseDamage;
                    baseDamage = criticalDamage;
                }

                result.value = target is PlayerManager magicTarget
                    ? magicTarget.TakeDirectDamage(baseDamage, true)
                    : target.TakeDamageRaw(baseDamage, true);
                result.message = $"{attacker.name}の{skill.skillName}！\n{result.value}ダメージ！";
                if (skill.mpDrain > 0)
                {
                    int drained = Mathf.Min(skill.mpDrain, target.mp);
                    target.mp -= drained;
                    result.message += $"\nMPを{drained}失った！";
                }

                break;
            }

            case SkillType.Heal:
            {
                int heal = Mathf.Max(1, skill.power + Mathf.RoundToInt(attacker.mag * skill.multiplier));
                result.value = Heal(target, heal);
                result.message = $"{attacker.name}の{skill.skillName}！\n{result.value}回復！";
                break;
            }

            case SkillType.RecoverMp:
            {
                int beforeMp = target.mp;
                target.RecoverMp(skill.power);
                result.value = target.mp - beforeMp;
                result.message = $"{attacker.name}の{skill.skillName}！\nMPが{result.value}回復！";
                break;
            }

            case SkillType.Buff:
                result.message = $"{skill.skillName}!";
                ApplyBuff(target, skill, ref result);
                break;
            case SkillType.Debuff:
            {
                result.message = $"{attacker.name}の{skill.skillName}！";
                ApplyDebuff(target, skill, ref result);
                break;
            }
        }

        ApplyStatusEffect(attacker, target, skill, ref result);
        if (cooldowns != null)
        {
            cooldowns.StartCooldown(skill);
        }

        return result;
    }

    private static void ApplyBuff(UnitBase target, SkillData skill, ref Result result)
    {
        if (skill.buff == null)
        {
            return;
        }

        if (target is not EnemyManager enemy)
        {
            return;
        }

        switch (skill.buff.type)
        {
            case BuffType.DefenseUp:
                enemy.ApplyDefenseBuff(skill.buff);
                result.message += "\n防御力が上がった！";
                break;
            case BuffType.MagicDefenseUp:
                enemy.ApplyMagicDefenseBuff(skill.buff);
                result.message += "\n魔法防御力が上がった！";
                break;
        }
    }

    private static void ApplyDebuff(UnitBase target, SkillData skill, ref Result result)
    {
        if (skill.debuff == null)
        {
            return;
        }

        if (Random.value > skill.applyChance)
        {
            result.message += "\nデバフは効かなかった！";
            return;
        }

        if (target is not EnemyManager enemy)
        {
            return;
        }

        switch (skill.debuff.type)
        {
            case DebuffType.Deficiency:
                result.message += "\n欠損させた！";
                break;
        }
    }

    private static void ApplyStatusEffect(UnitBase attacker, UnitBase target, SkillData skill, ref Result result)
    {
        if (skill.statusEffect == null)
        {
            return;
        }

        if (Random.value > skill.applyChance)
        {
            return;
        }

        if (target is EnemyManager enemy)
        {
            if (skill.statusEffect.type == StatusEffectType.Burn)
            {
                bool applied = enemy.ApplyBurn(skill.statusEffect);
                if (applied)
                {
                    result.message += "\n火傷を与えた！";
                }
                else
                {
                    result.message += "\n別の状態異常が有効なため、火傷は付与されなかった！";
                }
            }
        }

        if (target is PlayerManager player)
        {
            if (skill.statusEffect.type == StatusEffectType.Poison)
            {
                bool applied = player.ApplyPoison(skill.statusEffect);
                if (applied)
                {
                    result.message += "\n毒状態になった！";
                }
            }
        }
    }

    public static void PreparePlayerAttack(PlayerManager player, ref AttackContext context)
    {
        float multiplier = player.BattleEffects.ConsumeAttackEffects(
            context.sourceSkill,
            out float aimAccuracy,
            out float aimPartMultiplier);
        context.baseDamage = Mathf.Max(1, Mathf.RoundToInt(context.baseDamage * multiplier));
        context.accuracyBonus = aimAccuracy;
        context.preparedPartDamageMultiplier = aimPartMultiplier;
    }

    // スキルデータの補助効果（selfEffects）を上から順にかける。補助効果がないスキルは false を返し、通常の処理に進む
    private static bool ExecuteSelfEffects(UnitBase user, SkillData skill, ref Result result)
    {
        if (skill.selfEffects == null || skill.selfEffects.Count == 0)
        {
            return false;
        }

        var player = user as PlayerManager;
        var enemy = user as EnemyManager;
        string effectMessages = "";
        foreach (SelfEffect effect in skill.selfEffects)
        {
            if (effect == null)
            {
                continue;
            }

            switch (effect.type)
            {
                case SelfEffectType.Guard:
                    if (player != null)
                    {
                        player.BattleEffects.GrantGuard(effect.rate);
                    }

                    break;
                case SelfEffectType.Aim:
                    if (player != null)
                    {
                        player.BattleEffects.GrantAim(effect.rate, effect.multiplier);
                    }

                    break;
                case SelfEffectType.RemovePoison:
                    if (player != null)
                    {
                        player.RemovePoison();
                    }

                    break;
                case SelfEffectType.HealMaxHpRate:
                    result.value += Heal(user, Mathf.Max(1, Mathf.RoundToInt(user.maxHp * effect.rate)));
                    break;
                case SelfEffectType.EmpowerPhysical:
                    if (player != null)
                    {
                        player.BattleEffects.GrantEmpoweredAttacks(effect.count, effect.multiplier);
                    }
                    else if (enemy != null)
                    {
                        enemy.BattleEffects.GrantEmpoweredAttacks(effect.count, effect.multiplier);
                    }

                    break;
                case SelfEffectType.Frenzy:
                    if (player != null)
                    {
                        player.BattleEffects.GrantFrenzy(effect.count, effect.multiplier);
                        effectMessages += $"\n{effect.count}ターンの間、与えるダメージと受けるダメージが{effect.multiplier}倍になった！";
                    }

                    break;
                case SelfEffectType.Ward:
                    if (enemy != null)
                    {
                        enemy.BattleEffects.GrantWard(effect.multiplier);
                    }

                    break;
            }
        }

        result.hit = true;
        result.message = $"{user.name}の{skill.skillName}！" + effectMessages;
        if (result.value > 0)
        {
            result.message += $"\nHPを{result.value}回復した！";
        }

        return true;
    }

    private static int Heal(UnitBase target, int amount)
    {
        int before = target.hp;
        target.hp = Mathf.Min(target.maxHp, target.hp + amount);
        return target.hp - before;
    }
}
