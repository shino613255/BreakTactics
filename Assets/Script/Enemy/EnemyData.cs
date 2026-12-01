using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Enemy/Enemy Data", fileName = "EnemyData_")]
public class EnemyData : ScriptableObject
{
    [System.Serializable]
    public class PartDamageMultiplier
    {
        public PartType partType;
        [Min(0.01f)] public float physicalMultiplier = 1f;
        [Min(0.01f)] public float magicMultiplier = 1f;
    }

    [Header("基本情報")]
    public string enemyName;
    public GameObject prefab; 

    [Header("基本ステータス")]
    public int maxHp = 1;
    public int maxMp = 0;

    public int at = 1;
    public int mag = 0;

    public int def = 0;
    public int mdef = 0;

    [Range(0f, 1f)]
    public float evasionRate = 0f;             

    [Header("パフォーマンス / 演出")]
    public GameObject damageEffect;    

    [Tooltip("使えるスキル一覧（任意）")]
    
    public List<SkillData> skillList = new();       

    // 予告対象は参照で照合するため、skillList にも同じスキルアセットを登録する。
    [Header("攻撃予告")]
    public SkillData AnnouncementSkillName;

    [Tooltip("攻撃予告の出し方。役割が Attacker と Tank の敵で使う（Caster・Brute は役割の処理で1回構える）")]
    public AnnouncementStyle announcementStyle = AnnouncementStyle.SameTurn;

    [Header("燃焼")]
    [Tooltip("燃焼中に毎ターン受けるダメージ（最大HPに対する割合）")]
    [Range(0f, 1f)]
    public float burnDamageRate = 0.05f;

    [Header("部位別ダメージ倍率")]
    public List<PartDamageMultiplier> partDamageMultipliers = new();

    public float GetPartDamageMultiplier(PartType partType, SkillType attackType)
    {
        if (partDamageMultipliers == null) return 1f;
            

        foreach (PartDamageMultiplier entry in partDamageMultipliers)
        {
            if (entry == null || entry.partType != partType)
                continue;

            float multiplier = attackType == SkillType.Magic
                ? entry.magicMultiplier 
                : entry.physicalMultiplier;

            return multiplier > 0f ? multiplier : 1f;
        }

        return 1f;
    }

    [Header("敵の役割（戦い方のタイプ）")]
    public EnemyRole role = EnemyRole.Attacker;

    // 予告したターンに発動する Attacker（予告後に手を破壊すると中断できる）。
    public bool UsesSameTurnAnnouncement => role == EnemyRole.Attacker &&
        announcementStyle == AnnouncementStyle.SameTurn && AnnouncementSkillName != null;

    // 1回構えてから発動する Attacker。
    public bool UsesChargeOnceAnnouncement => role == EnemyRole.Attacker &&
        announcementStyle == AnnouncementStyle.ChargeOnce && AnnouncementSkillName != null;

    // HP減少で重撃を解禁し、毒・回復などの専用行動も使う Tank。
    public bool UsesHeavyAttackTactics => role == EnemyRole.Tank &&
        announcementStyle == AnnouncementStyle.HeavyAttack;

    // Caster と Brute は、予告する技を1回構えてから発動する。
    public bool UsesRoleCharge => role == EnemyRole.Caster || role == EnemyRole.Brute;

    [Header("BGM")]
    public AudioClip Battlebgm;
}
