using System.Collections.Generic;
using UnityEngine;

public sealed class PlayerBattleState
{
    private const float InsightMpCostRate = 0.8f;
    private const float AimAccuracyBonus = 0.15f;
    private const float AimPartDamageMultiplier = 1.25f;
    private const float MartialArtDamageMultiplier = 1.15f;
    private const float WarCryDamageMultiplier = 1.25f;
    private const int WarCryAttackCount = 2;
    private const float TacticalSlashBonusPerTechnique = 0.1f;
    private const float GuardSlashReduction = 0.25f;
    private const float DefensiveStanceDamageMultiplier = 0.85f;
    private const float FrenzyDamageMultiplier = 2f;
    // 使ったターンと次のターンの2ターン分。敵の行動が終わるたびに1減らす
    private const int FrenzyTurnCount = 2;

    private readonly HashSet<PartType> learnedTechniques = new HashSet<PartType>();
    private int playerTurn;
    private int aimGrantedTurn;

    public int TechniqueCount => learnedTechniques.Count;

    public bool HasInsight => learnedTechniques.Contains(PartType.Face);

    public bool HasMartialArt => learnedTechniques.Contains(PartType.Hand);

    public bool HasDefensiveStance => learnedTechniques.Contains(PartType.Leg);

    public float GuardReduction { get; private set; }

    public bool IsAiming { get; private set; }

    public int EmpoweredAttacks { get; private set; }

    public int FrenzyTurnsLeft { get; private set; }

    public bool IsFrenzied => FrenzyTurnsLeft > 0;

    public void Reset()
    {
        learnedTechniques.Clear();
        playerTurn = 0;
        GuardReduction = 0f;
        IsAiming = false;
        EmpoweredAttacks = 0;
        FrenzyTurnsLeft = 0;
    }

    public bool LearnTechnique(PlayerRole role, BodyPart part)
    {
        // 左右の手は同じ戦技なので、破壊した部位の種類で重複を防ぐ
        return role == PlayerRole.Warrior && part != null && part.IsBroken && part.partType != PartType.Belly &&
            learnedTechniques.Add(part.partType);
    }

    public int GetMpCost(int baseCost)
    {
        if (baseCost <= 0)
        {
            return 0;
        }

        return HasInsight ? Mathf.Max(1, Mathf.CeilToInt(baseCost * InsightMpCostRate)) : baseCost;
    }

    public void BeginPlayerTurn() => playerTurn++;

    public void EndPlayerTurn()
    {
        // 使用したターンの追加行動にも使えるよう、狙いは次のプレイヤーターン終了まで残す
        if (IsAiming && playerTurn > aimGrantedTurn)
        {
            IsAiming = false;
        }
    }

    public void EndEnemyAction()
    {
        GuardReduction = 0f;
        if (FrenzyTurnsLeft > 0)
        {
            FrenzyTurnsLeft--;
        }
    }

    // 堅守と守りの一閃が重なったときは、強い方の軽減率を使う
    public void GrantGuard(float reduction) => GuardReduction = Mathf.Max(GuardReduction, reduction);

    public void GrantAim()
    {
        IsAiming = true;
        aimGrantedTurn = playerTurn;
    }

    public void GrantWarCry() => EmpoweredAttacks = WarCryAttackCount;

    // 効果中に使い直した場合は、残りターンを加算せず2ターンに戻す
    public void GrantFrenzy() => FrenzyTurnsLeft = FrenzyTurnCount;

    public float ConsumeAttackEffects(SkillData skill, out float accuracyBonus, out float partMultiplier)
    {
        accuracyBonus = IsAiming ? AimAccuracyBonus : 0f;
        partMultiplier = IsAiming ? AimPartDamageMultiplier : 1f;
        IsAiming = false;
        bool physical = skill == null || skill.skillType == SkillType.Physical;
        float multiplier = physical && HasMartialArt ? MartialArtDamageMultiplier : 1f;
        if (physical && EmpoweredAttacks > 0)
        {
            multiplier *= WarCryDamageMultiplier;
            EmpoweredAttacks--;
        }

        if (skill != null && skill.id == SkillId.Warrior_TacticalSlash)
        {
            multiplier *= 1f + TacticalSlashBonusPerTechnique * TechniqueCount;
        }

        if (skill != null && skill.id == SkillId.Warrior_GuardSlash)
        {
            GrantGuard(GuardSlashReduction);
        }

        // 狂化は物理・魔法を問わず、通常攻撃とスキル攻撃のダメージを2倍にする
        if (IsFrenzied)
        {
            multiplier *= FrenzyDamageMultiplier;
        }

        return multiplier;
    }

    public int ReduceDirectDamage(int damage)
    {
        float multiplier = (HasDefensiveStance ? DefensiveStanceDamageMultiplier : 1f) * (1f - GuardReduction);
        // 狂化中は敵からの直接ダメージも2倍。毒・反射・自傷はこの処理を通らないので対象外
        if (IsFrenzied)
        {
            multiplier *= FrenzyDamageMultiplier;
        }

        return Mathf.Max(1, Mathf.RoundToInt(damage * multiplier));
    }
}
