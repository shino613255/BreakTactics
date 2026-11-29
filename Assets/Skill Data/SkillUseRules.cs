using UnityEngine;

public static class SkillUseRules
{
    private const float BloodPriceHpCostRate = 0.1f;
    private const float BloodFuryHpCostRate = 0.08f;

    public static bool IsDirectAttack(SkillData skill) => skill != null &&
        (skill.skillType == SkillType.Physical || skill.skillType == SkillType.Magic);

    public static int HpCost(UnitBase user, SkillData skill)
    {
        float rate;
        switch (skill.id)
        {
            case SkillId.Berserker_BloodPrice:
                rate = BloodPriceHpCostRate;
                break;
            case SkillId.Raider_BloodFury:
                rate = BloodFuryHpCostRate;
                break;
            default:
                rate = 0f;
                break;
        }

        return rate > 0f ? Mathf.Max(1, Mathf.CeilToInt(user.maxHp * rate)) : 0;
    }

    public static int MpCost(UnitBase user, SkillData skill) => user is PlayerManager player
        ? player.GetSkillMpCost(skill)
        : Mathf.Max(0, skill.mpCost);

    public static bool CanUse(UnitBase user, UnitBase target, SkillData skill, out string reason)
    {
        reason = "スキルを使用できない。";
        if (user == null || target == null || skill == null || !user.IsAlive || !target.IsAlive)
        {
            return false;
        }

        if (skill.targetType == TargetType.Self ? target != user : target == user)
        {
            return false;
        }

        // 編成したスキルは、準備画面で職業データの Class Skills と共通スキルの登録を確認済み
        if (user is PlayerManager player && !player.HasSkill(skill))
        {
            reason = "この職業では使用できないスキル。";
            return false;
        }

        if (user is EnemyManager &&
            ((skill.id > SkillId.None && skill.id < SkillId.Auditor_ArcaneBolt) ||
            skill.id == SkillId.Berserker_Frenzy || skill.id == SkillId.Mage_ManaCharge ||
            skill.id == SkillId.Mage_Heal || skill.id == SkillId.Common_Heal))
        {
            return false;
        }

        if (user is EnemyManager enemy && ExpansionEnemyAction.IsSealed(enemy, skill))
        {
            return false;
        }

        var cooldowns = user.GetComponent<SkillCooldowns>();
        if (cooldowns != null && !cooldowns.IsReady(skill))
        {
            reason = $"{skill.skillName}はクールダウン中！";
            return false;
        }

        if (user.mp < MpCost(user, skill))
        {
            reason = "MPが足りない！";
            return false;
        }

        if (user.hp <= HpCost(user, skill))
        {
            reason = "HPコストを支払うと倒れてしまう！";
            return false;
        }

        if (skill.id == SkillId.Common_Antidote && (user is not PlayerManager poisoned || !poisoned.IsPoisoned))
        {
            reason = "毒状態ではない。";
            return false;
        }

        if (skill.id == SkillId.Common_FirstAid && user.hp >= user.maxHp)
        {
            reason = "HPは満タン。";
            return false;
        }

        if (skill.id == SkillId.Raider_BloodFury && user is EnemyManager raider && raider.BattleEffects.EmpoweredAttacks > 0)
        {
            return false;
        }

        if (skill.id == SkillId.Pilgrim_TalismanWard && user is EnemyManager pilgrim && pilgrim.BattleEffects.HasWard)
        {
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public static bool TryPay(UnitBase user, UnitBase target, SkillData skill, out string reason)
    {
        if (!CanUse(user, target, skill, out reason))
        {
            return false;
        }

        user.mp -= MpCost(user, skill);
        user.hp -= HpCost(user, skill);
        return true;
    }
}
