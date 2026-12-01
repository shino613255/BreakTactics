// 魔法使いの職業固有処理。固有パッシブなし。
public class MageClassAction : IPlayerClassAction
{
    public bool OnPartBroken(PlayerManager player, BodyPart part) => false;
}
