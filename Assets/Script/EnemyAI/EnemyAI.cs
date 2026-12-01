using System.Collections.Generic;
using UnityEngine;
using System.Linq;

public class EnemyAI : MonoBehaviour
{
    private Dictionary<EnemyRole, IEnemyRoleAction> roleActions;
    private TankBossRoleAction tankBossAction;

    public bool IsBossHeavyAttackUnlocked => tankBossAction?.IsHeavyAttackUnlocked ?? false;

    public SkillData PendingBossHeavyAttack => tankBossAction?.PendingHeavyAttack;

    private void Awake()
    {
        tankBossAction = new TankBossRoleAction();
        roleActions = new Dictionary<EnemyRole, IEnemyRoleAction>
        {
            { EnemyRole.Attacker, new AttackerRoleAction() },
            { EnemyRole.Tank, new TankRoleAction() },
            { EnemyRole.Speed, new SpeedRoleAction() },
            { EnemyRole.Caster, new CasterRoleAction() },
            { EnemyRole.Brute, new BruteRoleAction() },
            { EnemyRole.Warden, new WardenRoleAction() }
        };
    }

    public SkillData ChooseSkill(EnemyManager enemy)
    {
        return ChooseSkill(enemy, 0);
    }

    public SkillData ChooseSkill(EnemyManager enemy, int cooldownTicksBeforeAction)
    {
        return ChooseSkill(enemy, cooldownTicksBeforeAction, null);
    }

    public SkillData ChooseSkill(
        EnemyManager enemy,
        int cooldownTicksBeforeAction,
        PlayerManager player,
        bool allowBossHeavyAttackStance = false)
    {
        if (enemy == null || enemy.data == null)
        {
            return null;
        }

        List<SkillData> pool = new();

        if (enemy.data.skillList != null)
        {
            pool.AddRange(enemy.data.skillList);
        }

        SkillCooldowns cooldowns = enemy.GetComponent<SkillCooldowns>();
        pool = pool
            .Where(s => s != null)
            .Where(s => s.mpCost <= enemy.mp)
            .Where(s => cooldowns == null || cooldowns.IsReadyAfterTicks(s, cooldownTicksBeforeAction))
            .ToList();
        // 重撃を使うタンクは、スキル候補が空でも現在HPに応じた戦術の解禁を判定する。
        if (enemy.data.UsesHeavyAttackTactics)
        {
            return tankBossAction.ChooseSkill(enemy, pool, player, allowBossHeavyAttackStance);
        }

        if (pool.Count == 0)
        {
            return null;
        }

        if (roleActions != null && roleActions.TryGetValue(enemy.data.role, out IEnemyRoleAction roleAction))
        {
            return roleAction.ChooseSkill(enemy, pool, player);
        }

        return null;
    }

    public SkillData TakePendingBossHeavyAttack(EnemyManager enemy)
    {
        return tankBossAction?.TakePendingHeavyAttack(enemy);
    }

    public void ResetBattleState()
    {
        tankBossAction?.ResetState();
    }
}
