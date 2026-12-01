// 戦士の固有パッシブ「戦技習得」。顔・手・脚の新規破壊で、その戦闘中のみ戦技を得る。
// 戦技の効果（MP軽減・物理ダメージ増加・被ダメージ軽減）は PlayerBattleState が適用する。
public class WarriorClassAction : IPlayerClassAction
{
    public bool OnPartBroken(PlayerManager player, BodyPart part) =>
        player != null && player.BattleEffects.LearnTechnique(part);
}
