using System;
using UnityEngine;

// 補助スキル（自分が対象のスキル）の効果の種類。数値で保存されるため、追加は末尾に行う。
public enum SelfEffectType
{
    // 次の敵の行動まで、受ける直接ダメージを rate の割合だけ軽減する（プレイヤーのみ）。
    Guard,
    // 次の攻撃1回の命中率に rate を加算し、部位ダメージを multiplier 倍にする（プレイヤーのみ）。
    Aim,
    // 毒を解除する（プレイヤーのみ）。
    RemovePoison,
    // 最大HP × rate を回復する。
    HealMaxHpRate,
    // 次の物理攻撃 count 回のダメージを multiplier 倍にする。命中しなくても回数を消費する。
    EmpowerPhysical,
    // count ターンの間、与ダメージと受ける直接ダメージを multiplier 倍にする（プレイヤーのみ）。
    Frenzy,
    // 次のプレイヤーターン終了まで、本体が受ける直接ダメージを multiplier 倍にする（敵のみ）。
    Ward
}

// 補助スキルの効果1件分。種類ごとに使用する数値が異なり、未使用の数値は無視する。
[Serializable]
public sealed class SelfEffect
{
    public SelfEffectType type;

    [Tooltip("割合（0〜1）。Guard：軽減率　Aim：命中率に足す値　HealMaxHpRate：最大HPに対する回復の割合")]
    public float rate;

    [Tooltip("倍率。Aim：部位ダメージ　EmpowerPhysical：物理攻撃のダメージ　Frenzy：与える・受けるダメージ　Ward：受けるダメージ")]
    public float multiplier = 1f;

    [Tooltip("回数・ターン数。EmpowerPhysical：強化する攻撃の回数　Frenzy：続くターン数（使ったターンを含む）")]
    public int count;
}
