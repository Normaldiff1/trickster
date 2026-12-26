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

    /// <summary>Порты, реально занятые процессом (UDP + TCP), через iphlpapi.</summary>
    internal static class NetPorts
    {
        [System.Runtime.InteropServices.DllImport("iphlpapi.dll")]
        private static extern int GetExtendedUdpTable(IntPtr buffer, ref int size, bool order, int af, int tableClass, int reserved);

        [System.Runtime.InteropServices.DllImport("iphlpapi.dll")]
        private static extern int GetExtendedTcpTable(IntPtr buffer, ref int size, bool order, int af, int tableClass, int reserved);

        private static int Ntohs(int v)
        {
            return ((v & 0xFF) << 8) | ((v >> 8) & 0xFF);
        }

        private static Dictionary<int, SortedSet<int>> ReadTable(bool udp)
        {
            Dictionary<int, SortedSet<int>> map = new Dictionary<int, SortedSet<int>>();
            int size = 0;
            int af = 2;      // AF_INET
            int cls = udp ? 1 : 5;
            int rc = udp ? GetExtendedUdpTable(IntPtr.Zero, ref size, true, af, cls, 0)
                         : GetExtendedTcpTable(IntPtr.Zero, ref size, true, af, cls, 0);
            if (rc != 122 && size <= 0) return map;   // ERROR_INSUFFICIENT_BUFFER

            IntPtr buf = System.Runtime.InteropServices.Marshal.AllocHGlobal(size);
            try
            {
                rc = udp ? GetExtendedUdpTable(buf, ref size, true, af, cls, 0)
                         : GetExtendedTcpTable(buf, ref size, true, af, cls, 0);
                if (rc != 0) return map;

                int count = System.Runtime.InteropServices.Marshal.ReadInt32(buf);
                int rowSize = udp ? 12 : 24;
                IntPtr row = new IntPtr(buf.ToInt64() + 4);
                for (int i = 0; i < count; i++)
                {
                    IntPtr p = new IntPtr(row.ToInt64() + i * rowSize);
                    int localPort, pid;
                    if (udp)
                    {
                        localPort = System.Runtime.InteropServices.Marshal.ReadInt32(p, 4);
                        pid = System.Runtime.InteropServices.Marshal.ReadInt32(p, 8);
                    }
                    else
                    {
                        localPort = System.Runtime.InteropServices.Marshal.ReadInt32(p, 8);
                        pid = System.Runtime.InteropServices.Marshal.ReadInt32(p, 20);
                    }
                    int port = Ntohs(localPort & 0xFFFF);
                    if (pid <= 0 || port <= 0) continue;
                    SortedSet<int> set;
                    if (!map.TryGetValue(pid, out set)) { set = new SortedSet<int>(); map[pid] = set; }
                    set.Add(port);
                }
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(buf);
            }
            return map;
        }

        /// <summary>Порты для набора PID: объединение UDP и TCP.</summary>
        public static SortedSet<int> ForPids(IEnumerable<int> pids)
        {
            SortedSet<int> result = new SortedSet<int>();
            try
            {
                Dictionary<int, SortedSet<int>> udp = ReadTable(true);
                Dictionary<int, SortedSet<int>> tcp = ReadTable(false);
                foreach (int pid in pids)
                {
                    SortedSet<int> s;
                    if (udp.TryGetValue(pid, out s)) foreach (int p in s) result.Add(p);
                    if (tcp.TryGetValue(pid, out s)) foreach (int p in s) result.Add(p);
                }
            }
            catch
            {
            }
            return result;
        }

        /// <summary>Свернуть набор портов в компактную запись для winws.</summary>
        public static string ToRangeText(SortedSet<int> ports, out bool tooWide)
        {
            tooWide = false;
            if (ports == null || ports.Count == 0) return "";
            int min = ports.Min, max = ports.Max;
            if (ports.Count == 1) return min.ToString();
            if (max - min <= 3000) { tooWide = (max - min) > 1500; return min + "-" + max; }

            // иначе перечисляем отдельные порты, но не больше 8
            List<string> parts = new List<string>();
            foreach (int p in ports)
            {
                parts.Add(p.ToString());
                if (parts.Count >= 8) break;
            }
            tooWide = true;
            return string.Join(",", parts.ToArray());
        }
    }
}
