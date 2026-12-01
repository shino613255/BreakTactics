using System.Collections.Generic;

// 護符の巡礼者（Warden）の行動選択。HPが閾値以下なら再生祈祷 → 結界がなければ護符障壁 → 魔札投げ の優先順。
public class WardenRoleAction : IEnemyRoleAction
{
    private const float RenewalHpThreshold = 0.6f;

    public SkillData ChooseSkill(EnemyManager enemy, List<SkillData> pool, PlayerManager player)
    {
        var usable = pool.FindAll(s => !EnemySkillSeal.IsSealed(enemy, s));
        SkillData Find(SkillId id) => usable.Find(s => s.id == id);
        return (enemy.hp <= enemy.maxHp * RenewalHpThreshold ? Find(SkillId.Pilgrim_Renewal) : null)
            ?? (!enemy.BattleEffects.HasWard ? Find(SkillId.Pilgrim_TalismanWard) : null)
            ?? Find(SkillId.Pilgrim_TalismanBolt);
    }
}
