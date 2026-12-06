using System.Collections.Generic;

// 魔導監察官（Caster）の行動選択。プレイヤーにMPがあれば魔力徴収 → 禁呪光槍 → 防御アップが切れていればガード → 魔弾 の優先順。
public class CasterRoleAction : IEnemyRoleAction
{
    public SkillData ChooseSkill(EnemyManager enemy, List<SkillData> pool, PlayerManager player)
    {
        var usable = pool.FindAll(s => !EnemySkillSeal.IsSealed(enemy, s));
        SkillData Find(SkillId id) => usable.Find(s => s.id == id);
        // ガードは ID ではなく、防御アップのバフを持つスキルとして探す。
        SkillData guard = !enemy.IsDefenseBuffed
            ? usable.Find(s => s.skillType == SkillType.Buff && s.buff != null && s.buff.type == BuffType.DefenseUp)
            : null;
        return (player != null && player.mp > 0 ? Find(SkillId.Auditor_ManaLevy) : null)
            ?? Find(SkillId.Auditor_ChargedLance)
            ?? guard
            ?? Find(SkillId.Auditor_ArcaneBolt);
    }
}
