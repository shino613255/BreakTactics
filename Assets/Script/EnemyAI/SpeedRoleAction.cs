using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SpeedRoleAction : IEnemyRoleAction
{
    private const float HealHpThreshold = 0.6f;

    public SkillData ChooseSkill(
        EnemyManager enemy,
        List<SkillData> pool,
        PlayerManager player
    )
    {
        if (pool == null || pool.Count == 0)
        {
            return null;
        }

        // 回復スキルは、HPが最大HPの60%以下の場合のみ候補に含める。
        if (enemy.hp > enemy.maxHp * HealHpThreshold)
        {
            pool = pool.FindAll(s => s.skillType != SkillType.Heal);
            if (pool.Count == 0)
            {
                return null;
            }
        }

        if (Random.value < 0.4f)
        {
            return pool[
                Random.Range(
                    0,
                    pool.Count
                )
            ];
        }

        // スキルを使用しない場合は通常攻撃。
        return null;
    }
}