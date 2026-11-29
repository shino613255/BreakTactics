public enum SkillId
{
    // 数値で保存されたスキルIDを保つため、既存の並びは固定する
    None = 0,
    Warrior_BreakSlash,
    Warrior_GuardSlash,
    Warrior_TacticalSlash,
    Mage_FlamePiercer,
    Mage_FrostBind,
    Mage_ArcaneBurst,
    Berserker_Rend,
    Berserker_BloodPrice,
    Berserker_WarCry,
    Common_Guard,
    Common_Aim,
    Common_Antidote,
    Common_FirstAid,
    Common_PartProbe,
    Auditor_ArcaneBolt,
    Auditor_ManaLevy,
    Auditor_ChargedLance,
    Raider_CleavingBlow,
    Raider_BloodFury,
    Raider_ChargedAxe,
    Pilgrim_TalismanBolt,
    Pilgrim_TalismanWard,
    Pilgrim_Renewal,
    // 後から追加した固有スキル。番号を保つため末尾に置く
    Berserker_Frenzy,
    Mage_ManaCharge,
    // 魔法使い専用のヒール。敵用のヒール（ID None）とは別のスキルデータ
    Mage_Heal,
    // 自由スキル（全職業共通）のヒール。敵用・魔法使い用とは別のスキルデータ
    Common_Heal
}
