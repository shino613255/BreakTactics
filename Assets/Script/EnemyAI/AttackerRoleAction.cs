using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class AttackerRoleAction : IEnemyRoleAction
{
    public SkillData ChooseSkill(
        EnemyManager enemy,
        List<SkillData> pool,
        PlayerManager player
    )
    {
        float hpRate =
            (float)enemy.hp / enemy.maxHp;

        SkillData healSkill =
            pool.Find(
                s => s.skillType == SkillType.Heal
            );

        if (
            hpRate <= 0.5f && 
            healSkill != null &&
            Random.value < 0.3f 
        )
        {
            return healSkill;
        }

        List<SkillData> skillList =
            pool.FindAll(
                s =>
                    s.skillType == SkillType.Physical ||
                    s.skillType == SkillType.Magic
            );

        if (skillList.Count > 0)
        {
            return skillList[
                Random.Range(
                    0,
                    skillList.Count
                )
            ];
        }

        // 使用可能な攻撃スキルがない場合は通常攻撃。
        return null;
    }
}