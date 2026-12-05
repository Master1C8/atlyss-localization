using System;
using Localyssation.LanguageModule;
using Localyssation.Util;

namespace VNRevival.Atlyss
{
    internal static class CurrencyDisplay
    {
        internal static string CountedName(Language language, string stock, int amount)
        {
            if (language?.info.code == "ru-vnrevival" && stock == "Crowns")
            {
                int lastTwo = Math.Abs(amount % 100);
                if (lastTwo >= 11 && lastTwo <= 14)
                    return "крон";
                int last = lastTwo % 10;
                if (last == 1)
                    return "крона";
                if (last >= 2 && last <= 4)
                    return "кроны";
                return "крон";
            }
            return language?.TryGetString("VNREVIVAL_CURRENCY_" + KeyUtil.Normalize(stock) + "_NAME",
                out var translated) == true ? translated : stock;
        }
    }
}
