using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Trickster
{

    // ------------------------------------------------------------ детект игр

    internal sealed class GameDef
    {
        public string Title;
        public string[] Exes;       // без .exe, в нижнем регистре
        public string Ports;        // предполагаемые порты
        public int Mode;            // 1 = TCP+UDP, 2 = только TCP, 3 = только UDP
        public string Tip;

        public string ProtoText
        {
            get { return Mode == 2 ? "TCP" : (Mode == 3 ? "UDP" : "TCP+UDP"); }
        }
    }

    internal static class GameDb
    {
        public static readonly GameDef[] All = new GameDef[]
        {
            G("Counter-Strike 2", "27015-27050", 1, "Официальные серверы в этом диапазоне; для мастерской может понадобиться шире.", "cs2"),
            G("Dota 2", "27015-27050", 1, "Source-порты, обычно достаточно UDP.", "dota2"),
            G("CS:GO / Source-игры", "27015-27050", 1, "Старые Source-игры используют те же порты.", "csgo", "hl2"),
            G("Valorant", "5000-5500", 1, "Riot гоняет матчи и голос по UDP 5000-5500.", "valorant", "valorant-win64-shipping", "riotclientservices"),
            G("League of Legends", "5000-5500", 1, "Игра и голос Riot.", "league of legends", "leagueclientux"),
            G("Apex Legends", "1024-65535", 3, "Порты динамические: нужен широкий UDP, нагрузка выше обычной.", "r5apex"),
            G("PUBG", "7086-7995", 1, "Официальный диапазон PUBG.", "tslgame"),
            G("Escape from Tarkov", "20000-30000", 3, "Динамические UDP-порты игровой сессии.", "escapefromtarkov", "escapefromtarkov_be"),
            G("GTA V", "6672,61455-61458", 3, "Порты Rockstar Social Club и P2P-сессий.", "gta5", "gta5_enhanced"),
            G("Red Dead Redemption 2", "6672,61455-61458", 3, "Те же порты Rockstar, что и у GTA V.", "rdr2"),
            G("Minecraft (Java)", "25565", 2, "Только TCP. Если сервер на другом порту — впиши свой.", "javaw"),
            G("Rust", "28015-28017", 3, "UDP, порт сервера.", "rustclient"),
            G("Warframe", "4950-4955", 3, "UDP.", "warframe.x64"),
            G("Destiny 2", "3074,3097", 3, "UDP, консольные порты.", "destiny2"),
            G("Call of Duty (MW/Warzone)", "3074,3478-3479", 3, "UDP плюс STUN.", "cod", "modernwarfare"),
            G("Fortnite", "5222,5795-5847,12000-65000", 3, "Широкий диапазон, нагрузка заметно выше.", "fortniteclient-win64-shipping"),
            G("Overwatch 2", "3478-3479,5060,6250", 3, "UDP.", "overwatch"),
            G("Rainbow Six Siege", "3074,6015", 3, "UDP.", "rainbowsix", "rainbowsix_dx11", "rainbowsix_vulkan"),
            G("Roblox", "53640", 3, "UDP.", "robloxplayerbeta"),
            G("Among Us", "22023", 3, "UDP.", "among us", "amongus"),
            G("World of Tanks", "32800-32900", 1, "TCP+UDP, порт берётся из диапазона.", "worldoftanks", "tanki")
        };

        private static GameDef G(string title, string ports, int mode, string tip, params string[] exes)
        {
            GameDef d = new GameDef();
            d.Title = title;
            d.Ports = ports;
            d.Mode = mode;
            d.Tip = tip;
            d.Exes = exes;
            return d;
        }

        public static GameDef Match(string processName)
        {
            string key = (processName ?? "").ToLowerInvariant();
            foreach (GameDef d in All)
            {
                foreach (string e in d.Exes)
                {
                    if (key == e || key == e + ".exe") return d;
                }
            }
            return null;
        }
    }
}
