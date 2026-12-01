// 部位破壊によるスキル封印の判定。対象は魔導監察官・格闘家・護符の巡礼者のスキル。
// 各 RoleAction の行動選択と、SkillUseRules の使用判定から参照する。
public static class EnemySkillSeal
{
    private const int HandsRequiredToSealChargedAxe = 2;

    public static bool IsSealed(EnemyManager enemy, SkillData skill)
    {
        if (enemy == null || skill == null)
        {
            return false;
        }

        int hands = 0;
        bool face = false;
        foreach (BodyPart part in enemy.GetComponentsInChildren<BodyPart>(true))
        {
            // IsBroken は破壊不可部位では常に false。
            if (!part.IsBroken)
            {
                continue;
            }

            if (part.partType == PartType.Hand)
            {
                hands++;
            }

            if (part.partType == PartType.Face)
            {
                face = true;
            }
        }

        switch (skill.id)
        {
            case SkillId.Auditor_ManaLevy:
            case SkillId.Raider_BloodFury:
            case SkillId.Pilgrim_Renewal:
                return face;
            case SkillId.Auditor_ChargedLance:
            case SkillId.Pilgrim_TalismanWard:
                return hands > 0;
            case SkillId.Raider_ChargedAxe:
                return hands >= HandsRequiredToSealChargedAxe;
            default:
                return false;
        }
    }
}
