using System;
using System.Collections.Generic;
using System.Reflection;
using Server.Items;
using Server.Logging;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     What a stolen item fetches from a fence (Captain, 2026-10-18: Lord Blackthorn's cut taxes items too):
///     what an NPC vendor buys the plain item for (the type's price in the vendors' sell lists, the highest
///     where several buy it), times its stack, raised a little, never much, for a fine one: exceptional
///     (GM-crafted) x1.2, low quality x0.6, and per magic level (damage 4%, accuracy 2%, durability 1%, a
///     slayer 10%, armour's protection 4%), the whole raise at most x1.5. Not ModernUO's own sell price,
///     whose flat 100 gold a magic level makes a Vanquishing katana worth forty plain ones. Nothing a vendor
///     buys is worth nothing to a fence.
/// </summary>
public static class Fence
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(Fence));

    private static Dictionary<Type, int> _prices;

    public static int Value(Item item)
    {
        if (item == null || item.Deleted)
        {
            return 0;
        }

        _prices ??= LoadPrices();

        if (!_prices.TryGetValue(item.GetType(), out var price) || price <= 0)
        {
            return 0;
        }

        var raise = 1.0;
        var quality = 1.0;

        if (item is BaseWeapon w)
        {
            quality = w.Quality switch
            {
                WeaponQuality.Exceptional => 1.2,
                WeaponQuality.Low         => 0.6,
                _                         => 1.0
            };

            raise += 0.04 * (int)w.DamageLevel + 0.02 * (int)w.AccuracyLevel + 0.01 * (int)w.DurabilityLevel +
                     (w.Slayer != SlayerName.None ? 0.10 : 0);
        }
        else if (item is BaseArmor a)
        {
            quality = a.Quality switch
            {
                ArmorQuality.Exceptional => 1.2,
                ArmorQuality.Low         => 0.6,
                _                        => 1.0
            };

            raise += 0.04 * (int)a.ProtectionLevel + 0.01 * (int)a.Durability;
        }

        var factor = Math.Min(1.5, quality * raise);
        return (int)Math.Min(int.MaxValue, Math.Round((long)price * Math.Max(1, item.Amount) * factor));
    }

    // Every stock vendor's sell list, by item type: the highest a vendor pays for the plain thing.
    private static Dictionary<Type, int> LoadPrices()
    {
        var prices = new Dictionary<Type, int>();
        var table = typeof(GenericSellInfo).GetField("m_Table", BindingFlags.Instance | BindingFlags.NonPublic);
        var lists = 0;

        foreach (var type in typeof(SBInfo).Assembly.GetTypes())
        {
            if (!typeof(SBInfo).IsAssignableFrom(type) || type.IsAbstract || type.GetConstructor(Type.EmptyTypes) == null)
            {
                continue;
            }

            try
            {
                if (Activator.CreateInstance(type) is SBInfo { SellInfo: GenericSellInfo sell } &&
                    table?.GetValue(sell) is Dictionary<Type, int> entries)
                {
                    lists++;

                    foreach (var (itemType, price) in entries)
                    {
                        if (!prices.TryGetValue(itemType, out var known) || price > known)
                        {
                            prices[itemType] = price;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // A vendor list that can't be made on its own: its prices are left out.
            }
        }

        logger.Information("GTUO: fence prices for {Types} items from {Lists} vendor lists", prices.Count, lists);
        return prices;
    }
}
