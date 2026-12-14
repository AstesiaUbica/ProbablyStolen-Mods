using PSBatteryBank.Core;

namespace PSBatteryBank.Ui
{
    internal static class Loc
    {
        public static string T(string key, params object[] args)
        {
            return ModHelper.GetLocalized(Bank.ModId, key, args);
        }
    }
}
