using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    public static class CoastWallet
    {
        private const string Key = "CarCrash.Coins";
        private static readonly Dictionary<string,int> Sandbox = new();

        public static int GetInt(string key, int fallback = 0) => Application.isBatchMode
            ? Sandbox.TryGetValue(key, out var value) ? value : fallback
            : PlayerPrefs.GetInt(key, fallback);
        public static void SetInt(string key, int value)
        {
            if (Application.isBatchMode) Sandbox[key] = value;
            else PlayerPrefs.SetInt(key, value);
        }
        public static int Balance => Mathf.Max(0, GetInt(Key, 500));
        public static bool TrySpend(int cost)
        {
            if (cost <= 0 || Balance < cost) return false;
            SetInt(Key, Balance - cost);
            return true; // Caller saves the purchase and deduction together.
        }
        public static void Credit(int coins)
        {
            if (coins <= 0) return;
            SetInt(Key, (int)Math.Min(int.MaxValue, (long)Balance + coins));
            if (!Application.isBatchMode) PlayerPrefs.Save();
        }
    }
}
