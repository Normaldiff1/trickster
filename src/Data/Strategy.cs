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

    internal sealed class Strategy
    {
        public string Name;
        public string Note;
        public string Args;

        public override string ToString()
        {
            return Note != null && Note.Length > 0 ? Name + " — " + Note : Name;
        }
    }
}
