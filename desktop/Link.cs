using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Car401
{
    internal sealed class PortInfo
    {
        public string Name, Instance;
        public override string ToString() {return Name+"     ·     塔克 Horco CDC";}
        public static List<PortInfo> Find()
        {
            var found=new List<PortInfo>();
            var active=new HashSet<string>(SerialPort.GetPortNames(),StringComparer.OrdinalIgnoreCase);
            using (var lookup=new ManagementObjectSearcher("SELECT Name,PNPDeviceID,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPClass='Ports'"))
            using (var devices=lookup.Get()) {
                foreach (ManagementObject p in devices) using(p) {
                    string id=Convert.ToString(p["PNPDeviceID"]);
                    if(!id.StartsWith(@"USB\VID_FAED&PID_4873&MI_02\",StringComparison.OrdinalIgnoreCase) ||
                        Convert.ToInt32(p["ConfigManagerErrorCode"])!=0) continue;
                    Match match=Regex.Match(Convert.ToString(p["Name"]),@"\((COM\d+)\)",RegexOptions.IgnoreCase);
                    if(match.Success && active.Contains(match.Groups[1].Value))
                        found.Add(new PortInfo{Name=match.Groups[1].Value.ToUpperInvariant(),Instance=id});
                }
            }
            return SortPorts(found);
        }
        internal static List<PortInfo> SortPorts(IEnumerable<PortInfo> ports)
        {
            return ports.OrderBy(p=>int.Parse(p.Name.Substring(3),CultureInfo.InvariantCulture)).ToList();
        }
        public bool Present() {return Find().Any(p=>p.Name==Name && p.Instance==Instance);}
    }
    internal sealed class Radio
    {
        private readonly SerialPort port;
        public readonly PortInfo Info;
        public Radio(PortInfo info)
        {
            Info=info;
            if(!info.Present())throw new IOException("设备已变化，请先刷新串口。");
            port=new SerialPort(info.Name,9600,Parity.None,8,StopBits.One){
                DtrEnable=false,RtsEnable=false,Handshake=Handshake.None,ReadTimeout=20,WriteTimeout=45};
            try {
                port.Open();
                if(!info.Present())throw new IOException("串口身份变化，拒绝发送。");
            } catch {port.Dispose();throw;}
        }
        public void Write(byte[] f)
        {
            bool stop=f[2]=='X'||f[2]=='N';
            int pending=port.BytesToWrite;
            // Never stack stale movement in a stalled Windows output buffer.
            // X followed by M is the only deliberately adjacent control pair.
            if(pending>0 && stop) port.DiscardOutBuffer();
            if(pending>0 && !stop && !(f[2]=='M' && pending<=5))
                throw new IOException("串口有积压，已禁止后续运动帧。");
            port.Write(f,0,f.Length);
        }
        public byte[] Read()
        {
            int n=Math.Min(port.BytesToRead, 160);
            if(n==0)return null;
            byte[] buf=new byte[n]; int got=port.Read(buf,0,n);
            if(got!=n)Array.Resize(ref buf,got);
            return buf;
        }
        public Task CloseAsync()
        {
            return Task.Run(()=>{try{port.Dispose();}catch(Exception){ /* local state already locked */ }});
        }
    }
    internal sealed class Entry
    {
        public string Time, Path, Kind, Hex, Note;
        public string Display {
            get { return Time.Substring(11)+"    "+Kind.PadRight(4)+"   "+(Hex.Length==0?"":Hex.PadRight(17)+"   ")+Note; }
        }
        public static string HexOf(byte[] b){return b==null?"":BitConverter.ToString(b).Replace('-',' ');}
        public static string Field(string s) {
            if(!string.IsNullOrEmpty(s) && "=+-@\t\r".Contains(s[0].ToString()))s="'"+s;
            return "\""+s.Replace("\"","\"\"")+"\"";
        }
        public static void Save(string path,IEnumerable<Entry> rows) {
            using(var w=new StreamWriter(path,false,new UTF8Encoding(true))){
                w.WriteLine("时间,链路,类型,十六进制,说明");
                foreach(var e in rows)
                    w.WriteLine(string.Join(",",new[]{e.Time,e.Path,e.Kind,e.Hex,e.Note}.Select(Field)));
            }
        }
    }
}
