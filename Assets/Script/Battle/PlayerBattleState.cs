using System.Collections.Generic;
using UnityEngine;

public sealed class PlayerBattleState
{
    private const float InsightMpCostRate = 0.8f;
    private const float MartialArtDamageMultiplier = 1.15f;
    private const float TacticalSlashBonusPerTechnique = 0.1f;
    private const float GuardSlashReduction = 0.25f;
    private const float DefensiveStanceDamageMultiplier = 0.85f;

    private readonly HashSet<PartType> learnedTechniques = new HashSet<PartType>();
    private int playerTurn;
    private int aimGrantedTurn;
    // 補助スキルの数値はスキルデータから受け取り、効果が続く間ここに持っておく
    private float aimAccuracyBonus;
    private float aimPartDamageMultiplier = 1f;
    private float empoweredAttackMultiplier = 1f;
    private float frenzyDamageMultiplier = 1f;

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
        aimAccuracyBonus = 0f;
        aimPartDamageMultiplier = 1f;
        empoweredAttackMultiplier = 1f;
        frenzyDamageMultiplier = 1f;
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

    public void GrantAim(float accuracyBonus, float partDamageMultiplier)
    {
        IsAiming = true;
        aimGrantedTurn = playerTurn;
        aimAccuracyBonus = accuracyBonus;
        aimPartDamageMultiplier = partDamageMultiplier;
    }

    // 次の物理攻撃 count 回のダメージを multiplier 倍にする。使い直した場合は回数を加算せず上書きする
    public void GrantEmpoweredAttacks(int count, float multiplier)
    {
        EmpoweredAttacks = count;
        empoweredAttackMultiplier = multiplier;
    }

    // turns は使ったターンを含むターン数。敵の行動が終わるたびに1減らす
    // 効果中に使い直した場合は、残りターンを加算せず turns に戻す
    public void GrantFrenzy(int turns, float damageMultiplier)
    {
        FrenzyTurnsLeft = turns;
        frenzyDamageMultiplier = damageMultiplier;
    }

    public float ConsumeAttackEffects(SkillData skill, out float accuracyBonus, out float partMultiplier)
    {
        accuracyBonus = IsAiming ? aimAccuracyBonus : 0f;
        partMultiplier = IsAiming ? aimPartDamageMultiplier : 1f;
        IsAiming = false;
        bool physical = skill == null || skill.skillType == SkillType.Physical;
        float multiplier = physical && HasMartialArt ? MartialArtDamageMultiplier : 1f;
        if (physical && EmpoweredAttacks > 0)
        {
            multiplier *= empoweredAttackMultiplier;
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

        // 狂化は物理・魔法を問わず、通常攻撃とスキル攻撃のダメージに狂化の倍率をかける
        if (IsFrenzied)
        {
            multiplier *= frenzyDamageMultiplier;
        }

        return multiplier;
    }

    public int ReduceDirectDamage(int damage)
    {
        float multiplier = (HasDefensiveStance ? DefensiveStanceDamageMultiplier : 1f) * (1f - GuardReduction);
        // 狂化中は敵からの直接ダメージにも狂化の倍率をかける。毒・反射・自傷はこの処理を通らないので対象外
        if (IsFrenzied)
        {
            multiplier *= frenzyDamageMultiplier;
        }

        return Mathf.Max(1, Mathf.RoundToInt(damage * multiplier));
    }
}
