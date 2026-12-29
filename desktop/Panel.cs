using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Car401
{
    internal sealed class PanelWindow : Window
    {
        readonly FrameworkElement page;
        readonly DriveCore drive;
        readonly Diagram diagram = new Diagram();
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
        readonly Dictionary<char,Button> buttons=new Dictionary<char,Button>();
        readonly Queue<Entry> rows=new Queue<Entry>();
        readonly Dictionary<char,string> names=new Dictionary<char,string>{
            {'X',"已锁停"},{'M',"解锁"},{'N',"中立"},{'W',"前进"},{'S',"后退"},
            {'A',"原地左转"},{'D',"原地右转"},{'Q',"向左横移"},{'E',"向右横移"}};
        static readonly Dictionary<Key,char> hot=new Dictionary<Key,char>{
            {Key.W,'W'},{Key.S,'S'},{Key.A,'A'},{Key.D,'D'},{Key.Q,'Q'},{Key.E,'E'},
            {Key.Up,'W'},{Key.Down,'S'},{Key.Left,'A'},{Key.Right,'D'}};
        readonly bool testing;
        bool demo, busy, leaving, paused, changed, scanning;
        int sent, received, mock, collapsed;
        long lastDraw, lastScan;
        string previous="";
        Radio radio;
        Key held=Key.None;
        Button pointer;
        string PathLabel { get {return demo?"离线演练":radio==null?"本机":radio.Info.Name;} }
        bool Active { get {return demo || radio!=null;} }
        long Now { get {return testing ? 1000L : clock.ElapsedMilliseconds;} }
        T UI<T>(string n) where T:FrameworkElement { return (T)page.FindName(n); }
        Button B(string n){return UI<Button>(n);}
        TextBlock T(string n){return UI<TextBlock>(n);}
        ComboBox Ports { get {return UI<ComboBox>("Ports");} }
        ListBox History { get {return UI<ListBox>("History");} }
        Slider Speed { get {return UI<Slider>("Speed");} }
        static Brush ColorOf(string c){return (Brush)new BrushConverter().ConvertFromString(c);}
        static Stream Resource(string name){return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);}
        static BitmapImage Picture(string resource) {
            using(var s=Resource(resource)){
                var im=new BitmapImage(); im.BeginInit();im.CacheOption=BitmapCacheOption.OnLoad;
                im.StreamSource=s;im.EndInit();im.Freeze();return im;
            }
        }
        public PanelWindow(bool selftest)
        {
            testing=selftest;
            Title="401  ·  麦轮遥控台"; WindowStartupLocation=WindowStartupLocation.CenterScreen;
            var space=SystemParameters.WorkArea;
            Width=Math.Min(1172,space.Width*.94); Height=Math.Min(856,space.Height*.94);
            MinWidth=Math.Min(850,space.Width*.88); MinHeight=Math.Min(625,space.Height*.86);
            Background=ColorOf("#EFF3F6"); UseLayoutRounding=true;
            InputMethod.SetIsInputMethodEnabled(this,false);
            using(var s=Resource("Dashboard.xaml"))page=(FrameworkElement)XamlReader.Load(s);
            Content=page;
            UI<ContentControl>("Rover").Content=diagram;
            drive=new DriveCore(Send);
            Keys();
            B("Guide").Click+=(s,e)=>Wiring();
            B("Refresh").Click+=async(s,e)=>await Refresh();
            B("Connect").Click+=async(s,e)=>{if(radio!=null)Disconnect();else await Connect();};
            B("Demo").Click+=(s,e)=>Demo();
            B("Arm").Click+=(s,e)=>Arm();
            B("Stop").Click+=(s,e)=>Stop("已请求停车并上锁。");
            B("Pause").Click+=(s,e)=>{paused=!paused;B("Pause").Content=paused?"继续显示":"暂停显示";if(!paused)Repopulate();};
            B("Clear").Click+=(s,e)=>{rows.Clear();History.Items.Clear();sent=received=mock=0;collapsed=0;previous="";Counters();};
            B("Export").Click+=(s,e)=>Export();
            UI<CheckBox>("Changes").Click+=(s,e)=>{if(!paused)Repopulate();};
            B("Plus").Click+=(s,e)=>Step(5); B("Minus").Click+=(s,e)=>Step(-5);
            Speed.ValueChanged+=(s,e)=>{int v=Math.Max(10,Math.Min(70,(int)Math.Round(e.NewValue/5.0)*5));drive.SetDuty(v);Paint();};
            Ports.SelectionChanged+=(s,e)=>Paint();
            PreviewKeyDown+=KeyPressed;PreviewKeyUp+=KeyReleased;
            Deactivated+=(s,e)=>Away();
            StateChanged+=(s,e)=>{if(WindowState==WindowState.Minimized)Away();};
            Closing+=(s,e)=>{leaving=true;timer.Stop();if(Active)Disconnect();};
            timer.Interval=TimeSpan.FromMilliseconds(10);timer.Tick+=(s,e)=>OnTick();
            if(!testing)Loaded+=async(s,e)=>{timer.Start();await Refresh();};
            Say("未连接。先选塔克串口或离线演练；连接后需要手动解锁。");
            Paint();
        }
        private void Keys(){
            int[] pos={0,1,2,3,5,7};string[] arrows={"←","↑","→","↶","↷","↓"};
            for(int i=0;i<6;i++){
                char key="QWEADS"[i];
                var b=new Button{Style=(Style)UI<Grid>("Surface").FindResource("KeyButton"),Tag=key};
                var p=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                var code=new TextBlock{Text=key.ToString(),FontFamily=new FontFamily("Consolas"),FontSize=17,
                    FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
                p.Children.Add(new Border{Child=code,CornerRadius=new CornerRadius(5),Width=27,Height=28,
                    Background=ColorOf("#E0EBEF")});
                code.Foreground=ColorOf("#254452");
                p.Children.Add(new TextBlock{Text=arrows[i],FontFamily=new FontFamily("Segoe UI Symbol"),FontSize=21,
                    VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,6,2)});
                p.Children.Add(new TextBlock{Text=names[key].Replace("原地","").Replace("向",""),FontSize=14,VerticalAlignment=VerticalAlignment.Center});
                b.Content=p;
                Grid.SetColumn(b,pos[i]%3); Grid.SetRow(b,pos[i]/3);
                UI<Grid>("Pad").Children.Add(b);buttons.Add(key,b);
                b.PreviewMouseLeftButtonDown+=(s,e)=>{
                    e.Handled=true;
                    if(held!=Key.None||pointer!=null||!CanDrive()||!b.CaptureMouse())return;
                    pointer=b;Move(key);
                };
                b.PreviewMouseLeftButtonUp+=(s,e)=>{e.Handled=true;if(pointer==b)Release();};
                b.LostMouseCapture+=(s,e)=>{if(pointer==b)Release();};
                b.MouseMove+=(s,e)=>{ if(pointer==b && (!Inside(b)||e.LeftButton!=MouseButtonState.Pressed))Release();};
            }
        }
        static bool Inside(Button b) {
            var p=Mouse.GetPosition(b);return p.X>=0 && p.Y>=0 && p.X<b.ActualWidth && p.Y<b.ActualHeight;
        }
        bool CanDrive(){return (testing||IsActive) && Active && !busy && drive.Armed && !leaving;}
        void Step(int n){Speed.Value=Math.Max(10,Math.Min(70,Speed.Value+n));}
        void KeyPressed(object sender,KeyEventArgs e){
            Key k=e.Key==Key.System?e.SystemKey:e.Key;
            if(k==Key.Space||k==Key.Escape){e.Handled=true;if(!e.IsRepeat)Stop("已请求停车并上锁。");return;}
            if(Keyboard.Modifiers!=ModifierKeys.None && Keyboard.Modifiers!=ModifierKeys.Shift)return;
            if(k==Key.Add||k==Key.OemPlus||k==Key.Subtract||k==Key.OemMinus){
                e.Handled=true;if(!e.IsRepeat)Step(k==Key.Add||k==Key.OemPlus?5:-5);return;
            }
            char c;
            if(!hot.TryGetValue(k,out c))return;
            if(Ports.IsDropDownOpen)return;
            e.Handled=true;
            if(!CanDrive()||e.IsRepeat||held!=Key.None||pointer!=null)return;
            held=k;Move(c);
        }
        void KeyReleased(object sender,KeyEventArgs e){
            var k=e.Key==Key.System?e.SystemKey:e.Key;
            if(k!=Key.None && k==held){e.Handled=true;Release();}
        }
        void ClearHeldInput(){
            held=Key.None;
            var b=pointer;pointer=null;if(b!=null && b.IsMouseCaptured)b.ReleaseMouseCapture();
        }
        void Move(char c){
            if(!CanDrive()){ClearHeldInput();return;}
            try { drive.Press(c,Now);if(!drive.Armed)Expired();Paint(); }
            catch(Exception ex){Fault(ex.Message);}
        }
        void Release(){
            ClearHeldInput();
            if(!drive.Armed)return;
            try {drive.Release(Now);if(!drive.Armed)Expired();Paint();}
            catch(Exception ex){Fault(ex.Message);}
        }
        void Arm(){
            if(!Active || busy || leaving || (!testing && !IsActive))return;
            if(drive.Armed){Stop("已上锁。");return;}
            if(!testing && hot.Keys.Any(k=>Keyboard.IsKeyDown(k))){Say("请先松开所有方向键，再解锁。");return;}
            try {
                ClearHeldInput();drive.Arm(Now);
                Say(demo?"演练已解锁。所有指令只在本机生成。":"已写出解锁帧。按住方向键行驶，松开停车；空格上锁。");Paint();
            }catch(Exception ex){Fault(ex.Message);}
        }
        void Stop(string reason){
            ClearHeldInput();
            if(!Active){Say("本机已锁停，未连接串口。");Paint();return;}
            try{drive.Lock();Say(demo?"离线演练已锁停，未发送到设备。":reason);Paint();}
            catch(Exception ex){Fault(ex.Message);}
        }
        void Away(){if(drive.Armed)Stop("窗口失焦，已请求锁停。返回后请重新解锁。");}
        void Expired(){ClearHeldInput();Say("发送间隔超过保护阈值，已锁停。请检查电脑负载后重新解锁。");}
        void Fault(string error){
            ClearHeldInput();
            var old=radio;
            if(old!=null) {
                try{drive.Lock();}catch(Exception){}
                radio=null;old.CloseAsync();
            }
            demo=false;busy=false;
            Say("通信中断，本机已锁停；如车辆未停请切断电机电源。"+error);Paint();
        }
        async Task Refresh(){
            if(busy||Active||leaving)return;
            busy=true;Paint();
            try{
                var list=await Task.Run(()=>PortInfo.Find());if(leaving)return;
                SetPorts(list);
            }catch(Exception ex){Ports.ItemsSource=null;Say("读取设备失败："+ex.Message);}
            finally{busy=false;Paint();}
        }
        void SetPorts(List<PortInfo> list){
            Ports.ItemsSource=list; Ports.SelectedIndex=list.Count==1?0:-1;
            if(list.Count==0)Say("未检测到塔克。插入电脑端发射器后点「刷新」，或先离线演练。");
            else if(list.Count==1)Say("检测到塔克 "+list[0].Name+"。请确认电源和轮位，再点「连接串口」。");
            else Say("检测到多个塔克，请在下拉框中手动选择本车的串口。");
        }
        async Task Connect(){
            if(busy||Active||leaving||testing)return;
            var info=Ports.SelectedItem as PortInfo;if(info==null)return;
            busy=true;Paint();
            try{
                var open=await Task.Run(()=>new Radio(info));
                if(leaving){await open.CloseAsync();return;}
                radio=open;lastScan=clock.ElapsedMilliseconds;
                drive.Lock();
                Say("已打开 "+info.Name+"，已写入锁停帧。未确认无线链路，首次测试请架空四轮。");
            }catch(Exception ex){if(radio!=null)Fault(ex.Message);else Say("无法打开 "+info.Name+"，请关闭占用串口的网页或串口助手。"+ex.Message);}
            finally{busy=false;Paint();}
        }
        void Disconnect(){
            ClearHeldInput();string note=demo?"已结束演练，未使用真实串口。":"已请求锁停并关闭串口。";
            try{if(Active)drive.Lock();}
            catch(Exception ex){note="未确认锁停帧写出，请检查电机电源。"+ex.Message;}
            var old=radio;radio=null;demo=false;
            if(old!=null){var t=old.CloseAsync();if(leaving)t.Wait(320);}
            Say(note);Paint();
        }
        void Demo(){
            if(busy||radio!=null||leaving)return;
            if(demo){Disconnect();return;}
            demo=true;drive.Lock();Say("离线演练：不会打开串口。点「解锁控制」后按住 W 试一试。");Paint();
        }
        async void Scan(Radio expected){
            scanning=true;
            try{
                bool ok=await Task.Run(()=>expected.Info.Present());
                if(!ok && radio==expected && !leaving)Fault("设备已拔出，请重新连接。");
            }catch(Exception ex){if(radio==expected && !leaving)Fault("设备复查失败："+ex.Message);}
            finally{scanning=false;}
        }
        void OnTick(){
            if(leaving)return;
            try {
                long now=clock.ElapsedMilliseconds;
                if(drive.Armed){
                    if(!IsActive)Away();
                    else if((held!=Key.None && !Keyboard.IsKeyDown(held))||
                        (pointer!=null && (!Inside(pointer)||!pointer.IsMouseCaptured||Mouse.LeftButton!=MouseButtonState.Pressed)))Release();
                    else {
                        drive.Tick(now);
                        if(!drive.Armed){Expired();Paint();}
                    }
                }
                if(radio!=null){
                    var got=radio.Read();
                    if(got!=null && got.Length>0){
                        received+=got.Length;
                        for(int off=0;off<got.Length;off+=20){
                            var chunk=got.Skip(off).Take(20).ToArray();Record("RX",chunk,"收到 "+chunk.Length+" 字节，未解析");
                        }
                    }
                    if(!scanning && now-lastScan>=2500) {lastScan=now;Scan(radio);}
                }
                if(changed && now-lastDraw>95){lastDraw=now;changed=false;Counters();Tail();}
            }catch(Exception ex){Fault(ex.Message);}
        }
        void Send(byte[] data){
            if(!Active)throw new IOException("当前没有可用链路。");
            if(!demo){radio.Write(data);sent++;}else mock++;
            char c=(char)data[2];
            string desc=c+"  "+names[c]+"   "+data[3]+"%    SEQ "+data[1].ToString("D3")+"    CRC "+data[4].ToString("X2");
            Record(demo?"SIM":"TX",data,desc);
        }
        void Say(string m){T("Message").Text=m;T("Message").ToolTip=m;Record("SYS",null,m);}
        void Record(string kind,byte[] data,string note){
            var r=new Entry{Time=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff",CultureInfo.InvariantCulture),
                Path=PathLabel,Kind=kind,Hex=Entry.HexOf(data),Note=note};
            rows.Enqueue(r);if(rows.Count>5000)rows.Dequeue();
            if(!paused)ShowRow(r);
            changed=true;
        }
        void ShowRow(Entry e){
            bool frame=e.Kind=="TX"||e.Kind=="SIM";
            string key=frame?e.Kind+e.Hex.Substring(6,5):"";
            if(frame && UI<CheckBox>("Changes").IsChecked==true && key==previous && History.Items.Count>0) {
                int last=History.Items.Count-1;
                History.Items[last]=e.Display+"    × "+(++collapsed);return;
            }
            previous=key;collapsed=1;
            History.Items.Add(e.Display);
            if(History.Items.Count>240)History.Items.RemoveAt(0);
        }
        void Repopulate(){
            previous="";collapsed=0;History.Items.Clear();
            foreach(var r in rows.Skip(Math.Max(rows.Count-240,0)))ShowRow(r);
            Tail();
        }
        void Tail(){if(!paused && History.Items.Count!=0)History.ScrollIntoView(History.Items[History.Items.Count-1]);}
        void Counters(){T("Counters").Text="TX "+sent+"    RX "+received+" B    SIM "+mock;}
        void Export(){
            Away();
            var d=new SaveFileDialog{Title="导出最近 5000 条串口记录",Filter="CSV 日志|*.csv",FileName="401-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv"};
            if(d.ShowDialog(this)!=true)return;
            try{Entry.Save(d.FileName,rows);Say("已导出："+d.FileName);}
            catch(Exception ex){Say("无法导出："+ex.Message);}
        }
        void Wiring(){
            Away();
            var w=new Window{Owner=this,Title="接线示意图  ·  接线前断电",Width=Math.Min(960,SystemParameters.WorkArea.Width*.92),
                Height=Math.Min(895,SystemParameters.WorkArea.Height*.92),WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Background=ColorOf("#EFF3F6"),Content=new Image{Source=Picture("wiring.png"),Stretch=Stretch.Uniform}};
            w.ShowDialog();
        }
        void Paint(){
            bool armed=drive.Armed;char cmd=drive.Command;
            bool moving=DriveCore.Mask(cmd)!=0;
            B("Demo").IsEnabled=!busy&&radio==null;B("Demo").Content=demo?"退出演练":"离线演练";
            B("Refresh").IsEnabled=Ports.IsEnabled=!Active&&!busy;
            B("Connect").IsEnabled=!busy&&!demo&&(radio!=null||Ports.SelectedItem is PortInfo);
            B("Connect").Content=radio!=null?"断开串口":"连接串口";
            B("Arm").IsEnabled=Active&&!busy;B("Arm").Content=armed?"锁定控制":"解锁控制";
            T("Status").Text=busy?"正在检查设备…":demo?"●  离线演练":radio!=null?"●  串口已打开   "+radio.Info.Name:"○  未连接";
            T("Status").Foreground=ColorOf(demo?"#9B5A13":radio!=null?"#007F6F":"#567083");
            T("Duty").Text=drive.Duty+"%"; T("ActiveDuty").Text=moving?drive.Duty.ToString():"0";
            T("Mask").Text="P1 目标    0x"+DriveCore.Mask(cmd).ToString("X2");T("Action").Text=names[cmd];
            T("PadMode").Text=armed?(moving?"按住行驶":"已解锁"):"本机锁停";
            T("PadDetail").Text=demo?"仅本机演练":!Active?"未连接设备":armed?"松开即中立":"需手动解锁";
            B("Minus").IsEnabled=drive.Duty>10;B("Plus").IsEnabled=drive.Duty<70;
            foreach(var item in buttons){
                var b=item.Value;b.IsEnabled=armed;
                b.Background=ColorOf(item.Key==cmd?"#007A6D":"#F4F7F9");
                b.Foreground=ColorOf(item.Key==cmd?"#FFFFFF":"#19384A");
            }
            diagram.Command=cmd;Counters();
        }
        internal void OfflineTest(string folder){
            if(!testing)throw new InvalidOperationException();
            Content=null;
            Directory.CreateDirectory(folder);
            var one=new PortInfo{Name="COM3",Instance="sim-a"};
            var two=new PortInfo{Name="COM27",Instance="sim-b"};
            SetPorts(new List<PortInfo>{two});Paint();
            if(Ports.SelectedItem!=two||!B("Connect").IsEnabled)throw new Exception("single port");
            var list=PortInfo.SortPorts(new[]{two,one});SetPorts(list);Paint();
            if(list[0]!=one||Ports.SelectedIndex!=-1||B("Connect").IsEnabled)throw new Exception("multiple ports");
            Ports.SelectedIndex=1;
            if(Ports.SelectedItem!=two||!B("Connect").IsEnabled)throw new Exception("explicit choice");
            SetPorts(new List<PortInfo>());Paint();
            if(Ports.SelectedIndex!=-1||B("Connect").IsEnabled)throw new Exception("no ports");
            Console.WriteLine("PASS simulated ports: single, natural order, explicit choice for multiple, removed.");
            rows.Clear();History.Items.Clear();Say("离线自检：未打开串口。");
            if(drive.Armed||radio!=null||sent!=0)throw new Exception("startup");
            Snapshot(System.IO.Path.Combine(folder,"standby.png"));
            Demo();Arm();Move('Q');Paint();
            if(!drive.Armed || drive.Command!='Q'||T("Mask").Text.IndexOf("96",StringComparison.Ordinal)<0)throw new Exception("preview");
            Snapshot(System.IO.Path.Combine(folder,"demo.png"));
            Release();if(drive.Command!='N')throw new Exception("release");
            Away();if(drive.Armed||drive.Command!='X')throw new Exception("focus");
            foreach(var c in "WSADQE"){
                Arm();Move(c);if(drive.Command!=c)throw new Exception("direction");
                Release();Stop("TEST");
            }
            Demo();if(Active || radio!=null || sent!=0)throw new Exception("demo isolation");
            var wiring=Picture("wiring.png");if(wiring.PixelWidth!=1560||wiring.PixelHeight!=1400)throw new Exception("wiring asset");
            Entry.Save(System.IO.Path.Combine(folder,"demo-test.csv"),rows);
            Console.WriteLine("PASS WPF start locked, six directions, neutral, focus lock, demo exit, wiring, CSV; SIM="+mock+", hardware TX=0.");
        }
        void Snapshot(string path){
            var surface=UI<Grid>("Surface");
            page.Measure(new Size(1152,810));page.Arrange(new Rect(0,0,1152,810));page.UpdateLayout();
            Tail();page.UpdateLayout();
            var b=new RenderTargetBitmap(1152,810,96,96,PixelFormats.Pbgra32);b.Render(surface);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));using(var f=File.Create(path))enc.Save(f);
        }
    }
}
