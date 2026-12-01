public enum SkillId
{
    // 数値で保存されるため、既存の並びは変更しない。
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
    // 後から追加したスキル。番号を保つため末尾に追加する。
    Berserker_Frenzy,
    Mage_ManaCharge,
    // 魔法使い専用のヒール。敵用のヒール（ID None）とは別のスキルデータ。
    Mage_Heal,
    // 自由スキル用のヒール。対応するスキルデータは現在なし。
    Common_Heal
}
