namespace TWLK
{
    internal readonly struct TWLK_LoadoutKey
    {
        private readonly string barrel, feed, sight, grip, special, muzzle, railKnife, stock;
        private readonly int fireMode;
        private readonly string visualKey;

        public TWLK_LoadoutKey(string barrel, string feed, string sight, string grip,
            string special, int fireMode = 0, string muzzle = null, string visualKey = null, string railKnife = null, string stock = null)
        {
            this.barrel = barrel;
            this.feed = feed;
            this.sight = sight;
            this.grip = grip;
            this.special = special;
            this.muzzle = muzzle;
            this.fireMode = fireMode;
            this.visualKey = visualKey;
            this.railKnife = railKnife;
            this.stock = stock;
        }

        public bool Matches(TWLK_LoadoutKey other) =>
            barrel == other.barrel && feed == other.feed && sight == other.sight &&
            grip == other.grip && special == other.special && muzzle == other.muzzle && fireMode == other.fireMode && visualKey == other.visualKey && railKnife == other.railKnife && stock == other.stock;
    }
}
