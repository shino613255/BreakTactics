using System.Collections.Generic;

// 格闘家（Brute）の行動選択。破山斧 → 血気（強化が残っておらず、HPが足りる場合）→ 砕き割り の優先順。
public class BruteRoleAction : IEnemyRoleAction
{
    public SkillData ChooseSkill(EnemyManager enemy, List<SkillData> pool, PlayerManager player)
    {
        var usable = pool.FindAll(s => !EnemySkillSeal.IsSealed(enemy, s));
        SkillData Find(SkillId id) => usable.Find(s => s.id == id);

        // HP消費量は、実際の支払いと同じく SkillUseRules.HpCost で求める。
        SkillData bloodFury = Find(SkillId.Raider_BloodFury);
        return Find(SkillId.Raider_ChargedAxe)
            ?? (bloodFury != null &&
                enemy.BattleEffects.EmpoweredAttacks == 0 &&
                enemy.hp > SkillUseRules.HpCost(enemy, bloodFury)
                ? bloodFury
                : null)
            ?? Find(SkillId.Raider_CleavingBlow);
    }
}
