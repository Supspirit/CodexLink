using System;
using System.Windows;
namespace CodexLink;
public static class Program{
    [STAThread]
    public static int Main(string[] args){
        if(args.Length!=0)return 2;
        try{
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            app.DispatcherUnhandledException+=(s,e)=>{
                e.Handled=true;
                if(app.MainWindow is Dashboard view&&view.IsLoaded)view.UnexpectedError();
                else app.Shutdown(1);
            };
            return app.Run(new Dashboard(EnvironmentStore.Default()));
        }catch{
            MessageBox.Show("无法初始化，请核对本机 CODEX_HOME 路径和文件权限。","CodexLink",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 1;
        }
    }
}
