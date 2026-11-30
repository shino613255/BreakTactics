using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Player/Player Data", fileName = "PlayerData_")]
public class PlayerData : ScriptableObject
{
    [Header("基本情報")]
    public string playerName;
    public PlayerRole role;
    public Sprite portrait;

    [Header("初期ステータス")]
    public int startMaxHp;
    public int startMaxMp;
    public int startAt;
    public int startMag;
    public int startDef;
    public int startMdef;

    [Range(0f, 1f)]
    public float evasionRate; 

    [Header("固有情報")]
    public string uniquePassiveName;

    [TextArea]
    public string uniquePassiveDescription;

    [Header("固有スキル")]
    [Tooltip("準備画面で表示する、この職業の固有スキルの候補。この中から2つを選んで戦闘に持ち込む。")]
    public List<SkillData> classSkills = new();
}

public enum PlayerRole
{
    Warrior,
    Mage,
    Berserker
}
