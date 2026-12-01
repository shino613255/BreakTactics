using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public interface IEnemyRoleAction
{
    // pool は使用可能なスキル候補。player はプレイヤーの状態を参照する役割向け（null の場合あり）。
    SkillData ChooseSkill(
        EnemyManager enemy,
        List<SkillData> pool,
        PlayerManager player
    );
}