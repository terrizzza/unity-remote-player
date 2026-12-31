using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using UnityEditor;
using UnityEngine;

namespace Terrizzza.RemotePlayer
{
    // Who gets in: the PIN (a token of 4 digits), its limit of wrong tries and the names this server answers to.
    static partial class RemotePlayerServer
    {
        enum Access { Granted, Denied, Locked }

        // 4 digits are quick to guess. Each address gets FreeTries; every further miss doubles its wait, up to an hour.
        // SharedTries an hour for all addresses together stops whoever has many. Those that already got in, and this computer, keep out of that one.
        const int FreeTries = 5, SharedTries = 20, MaxWaitMinutes = 60;

        [Serializable]
        class Tries
        {
            public string ip;
            public int wrong;
            public long until; // UTC ticks
            public bool known; // got in before
        }

        [Serializable]
        class TriesTable
        {
            public List<Tries> list = new List<Tries>();
            public long hour; // UTC ticks when the shared count started
            public int wrong;
        }

        // shortcut: kept for the session, so restarting Unity forgets the misses; store it in EditorPrefs if that ever matters.
        const string TriesKey = "Terrizzza.RemotePlayer.Tries";
        static readonly object triesLock = new object();
        static TriesTable tries = new TriesTable();

        // Entering Play reloads the domain, which would otherwise give everybody new tries.
        static void LoadTries()
        {
            string saved = SessionState.GetString(TriesKey, "");
            if (saved != "") lock (triesLock) tries = JsonUtility.FromJson<TriesTable>(saved);
        }

        static void SaveTries()
        {
            lock (triesLock) SessionState.SetString(TriesKey, JsonUtility.ToJson(tries));
        }

        /// Any thread. The right one is refused too while locked: otherwise guessing could go on.
        static Access CheckAccess(IPAddress ip, string given, out int waitSeconds)
        {
            waitSeconds = 0;
            string token = RemotePlayerSettings.CachedToken;
            if (token == "") return Access.Granted;
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            string key = ip.ToString();
            lock (triesLock)
            {
                long now = DateTime.UtcNow.Ticks;
                if (now - tries.hour > TimeSpan.TicksPerHour) { tries.hour = now; tries.wrong = 0; }
                var mine = tries.list.Find(t => t.ip == key);
                long until = mine?.until ?? 0;
                if (tries.wrong >= SharedTries && !IPAddress.IsLoopback(ip) && !(mine?.known ?? false)) until = Math.Max(until, tries.hour + TimeSpan.TicksPerHour);
                if (until <= now)
                {
                    if (string.IsNullOrEmpty(given)) return Access.Denied; // only asking whether it is needed
                    if (mine == null) tries.list.Add(mine = new Tries { ip = key });
                    if (given == token)
                    {
                        mine.wrong = 0;
                        mine.known = true;
                        return Access.Granted;
                    }
                    mine.wrong++;
                    tries.wrong++;
                    if (mine.wrong < FreeTries) return Access.Denied;
                    until = mine.until = now + TimeSpan.TicksPerMinute * Math.Min(MaxWaitMinutes, 1 << Math.Min(mine.wrong - FreeTries, 10));
                }
                waitSeconds = (int)Math.Ceiling((until - now) / (double)TimeSpan.TicksPerSecond);
                return Access.Locked;
            }
        }

        /// "" removes it. Everybody connected has to come back in with the new one.
        public static void ChangePin(string pin)
        {
            if (pin != "" && !RemotePlayerSettings.IsPin(pin)) return;
            RemotePlayerSettings.Token = pin;
            lock (triesLock) tries = new TriesTable();
            foreach (var c in Client.All) c.Close();
        }

        static readonly string[] localSuffixes = { ".local", ".localhost", ".lan", ".home", ".internal", ".home.arpa", ".localdomain", ".ts.net" };

        /// A website can point its own domain at this computer and then pass for our page (DNS rebinding). An IP, a name without dots
        /// and these endings cannot belong to a website, so any other name is refused.
        static bool IsLocalName(string host)
        {
            if (string.IsNullOrEmpty(host)) return true; // browsers always send it
            int port = host.LastIndexOf(':');
            if (port > host.LastIndexOf(']')) host = host.Substring(0, port);
            host = host.TrimEnd('.');
            return !host.Contains('.') || IPAddress.TryParse(host, out _) || localSuffixes.Any(s => host.EndsWith(s, StringComparison.OrdinalIgnoreCase));
        }
    }
}
