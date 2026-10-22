// Золото игрока.
public static class GoldBank
{
    public static int Gold;

    public static void Set(int amount)
    {
        Gold = amount;
    }

    public static void Add(int amount)
    {
        Gold += amount;
    }

    // списать, если хватает
    public static bool TrySpend(int amount)
    {
        if (Gold < amount)
        {
            return false;
        }
        Gold -= amount;
        return true;
    }
}
