
public interface IPlayerClassAction
{
    // 部位の新規破壊時に呼ばれる。戦技などを得た場合は true を返す。
    bool OnPartBroken(PlayerManager player, BodyPart part);
}
