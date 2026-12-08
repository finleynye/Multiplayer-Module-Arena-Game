public class TaserPickup : Pickup
{
    //only consume the pickup if the player accepts the taser
    protected override bool Collect(PlayerTaser player) => player.CollectTaser();
}
