using System;
using System.IO;
using System.Windows;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
[assembly:AssemblyTitle("401 麦轮遥控台")]
[assembly:AssemblyProduct("401 麦轮遥控台")]
[assembly:AssemblyDescription("STC89 + L9110S 四驱手动控制 / Horco CDC")]
[assembly:AssemblyVersion("1.0.0.0")]
namespace Car401
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            bool test=args.Length==2 && args[0]=="--offline-test";
            try {
                bool first;
                using(var instance=new Mutex(true,test?null:@"Local\Car401_ManualX_Console_v1",out first)) {
                    if(!test && !first) {
                        MessageBox.Show("控制台已在运行，请切回原窗口。","401 · 麦轮遥控台");return 0;
                    }
                    var app=new Application();
                    var panel=new PanelWindow(test);
                    if(test){panel.OfflineTest(args[1]);return 0;}
                    return app.Run(panel);
                }
            } catch(Exception ex) {
                if(test)Console.Error.WriteLine(ex.ToString());
                else MessageBox.Show("软件已停止，请先切断电机电源。\n"+ex.GetBaseException().Message,"401 · 遥控台",MessageBoxButton.OK,MessageBoxImage.Warning);
                return 1;
            }
        }
    }
}
