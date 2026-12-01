using System.Collections.Generic;

// 職業（PlayerRole）と職業固有処理の対応表。職業を追加した場合はここに登録する。
public static class PlayerClassActions
{
    private static readonly Dictionary<PlayerRole, IPlayerClassAction> actions = new Dictionary<PlayerRole, IPlayerClassAction>
    {
        { PlayerRole.Warrior, new WarriorClassAction() },
        { PlayerRole.Mage, new MageClassAction() },
        { PlayerRole.Berserker, new BerserkerClassAction() }
    };

    public static IPlayerClassAction Get(PlayerRole role) =>
        actions.TryGetValue(role, out IPlayerClassAction action) 
        ? action 
        : null;
}
