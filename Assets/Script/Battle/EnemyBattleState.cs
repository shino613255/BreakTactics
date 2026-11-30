using UnityEngine;

public sealed class EnemyBattleState
{
    // 補助スキルの数値はスキルデータから受け取り、効果が続く間ここに持っておく
    private float wardDamageMultiplier = 1f;
    private float empoweredAttackMultiplier = 1f;

    public bool HasWard { get; private set; }

    public int EmpoweredAttacks { get; private set; }

    // 次のプレイヤーターンが終わるまで、本体が受ける直接ダメージを damageMultiplier 倍にする
    public void GrantWard(float damageMultiplier)
    {
        HasWard = true;
        wardDamageMultiplier = damageMultiplier;
    }

    public void EndPlayerTurn() => HasWard = false;

    // 次の物理攻撃 count 回のダメージを multiplier 倍にする
    public void GrantEmpoweredAttacks(int count, float multiplier)
    {
        EmpoweredAttacks = count;
        empoweredAttackMultiplier = multiplier;
    }

    public float ConsumePhysicalMultiplier()
    {
        if (EmpoweredAttacks <= 0)
        {
            return 1f;
        }

        EmpoweredAttacks--;
        return empoweredAttackMultiplier;
    }

    public int ReduceMainDirectDamage(int damage) => HasWard ? Mathf.Max(1, Mathf.RoundToInt(damage * wardDamageMultiplier)) : damage;

    public void Reset()
    {
        HasWard = false;
        EmpoweredAttacks = 0;
        wardDamageMultiplier = 1f;
        empoweredAttackMultiplier = 1f;
    }
}
