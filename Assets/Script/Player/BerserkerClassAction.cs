// バーサーカーの職業固有処理。固有パッシブなし。
public class BerserkerClassAction : IPlayerClassAction
{
    public bool OnPartBroken(PlayerManager player, BodyPart part) => false;
}
