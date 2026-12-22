public class TaserPickup : Pickup
{
    protected override bool Collect(PlayerTaser player)
    {
        return player.CollectTaser();
    }
}
