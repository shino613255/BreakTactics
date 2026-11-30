using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Skill/Skill Data", fileName = "Skill_")]
public class SkillData : ScriptableObject
{
    public SkillId id;

    [Header("基本")]
    public string skillName;
    [TextArea]
    public string description;

    [Header("コスト（任意）")]
    [Min(0)]
    public int mpCost = 0;
    [Min(0)]
    public int cooldown = 0;

    [Header("種別")]
    public SkillType skillType = SkillType.Physical;

    [Header("エフェクト")]
    public GameObject effectPrefab;
    public float effectDuration = 1.5f;
    public Vector2 effectOffset;

    [Header("威力")]
    [Tooltip("固定加算ダメージ/回復（使わないなら0でOK）")]
    public int power = 0;
    [Tooltip("AT/MAGなどのステータスに掛けるスキル倍率")]
    public float multiplier = 1f;

    [Header("命中率（0〜1）")]
    public float accuracy = 1f;

    [Header("クリティカル（任意）")]
    public bool canCrit = true;
    [Tooltip("クリ率の追加（0〜1）。例：0.1=+10%")]
    [Range(0f, 1f)]
    public float critBonus = 0f;

    [Header("対象")]
    public TargetType targetType = TargetType.Single;

    [Header("部位攻撃設定")]
    [Tooltip("このスキルで部位を選んで攻撃できるか")]
    public bool canTargetPart = true;
    [Tooltip("本体に入るダメージ倍率")]
    public float mainDamageRate = 1f;
    [Tooltip("部位に入るダメージ倍率")]
    public float partDamageRate = 1f;

    [Header("追加効果（状態異常）")]
    public StatusEffectData statusEffect;
    public BuffData buff;
    public DebuffData debuff;
    [Range(0f, 1f)]
    public float applyChance = 0.3f;

    [Header("命中時の追加効果")]
    [Tooltip("魔法攻撃が当たったとき、相手のMPをこの量だけ奪う（相手のMPが足りないときは残り全部）")]
    [Min(0)]
    public int mpDrain = 0;

    [Header("補助効果（自分が対象のスキル）")]
    [Tooltip("1つ以上あるときは、命中判定やダメージ計算をせず、上から順に効果をかける")]
    public List<SelfEffect> selfEffects = new List<SelfEffect>();

    [Header("効果音")]
    public AudioClip se;
}
