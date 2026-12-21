using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace HarnessPanel {
partial class Pulse {
    bool demoStartup,checking,downloading;
    string releaseStatus;
    Release available;
    TextBlock releaseNote,foldedRelease;
    readonly DispatcherTimer releaseTimer=new DispatcherTimer{Interval=TimeSpan.FromHours(1)};
    CancellationTokenSource updateRequest;
    static readonly string versionLabel="Версия "+Release.Current;
    internal static bool CheckDue(long previous,long now){
        return previous<=0 || previous>now || now-previous>=TimeSpan.TicksPerDay;
    }
    void ConfigureUpdates(){
        if(demo)return;
        releaseTimer.Stop();
        releaseTimer.Tick-=ScheduledCheck;
        if(!settings.checkUpdates)return;
        releaseTimer.Tick+=ScheduledCheck;releaseTimer.Start();
        ScheduledCheck(null,null);
    }
    void ScheduledCheck(object sender,EventArgs args){
        if(!closed && settings.checkUpdates && CheckDue(settings.lastCheck,DateTime.UtcNow.Ticks))CheckRelease(false);
    }
    void UpdateSettingsBadge(){
        Button settingsButton;
        if(closed || !controls.TryGetValue("settings",out settingsButton))return;
        var image=new Grid{Width=32,Height=32};
        Put(image,Center(art.Icon("gear",22)));
        string label="Настройки";
        if(available!=null){
            Put(image,new Border{Width=9,Height=9,Background=art.B(art.accent),BorderThickness=new Thickness(1),
                BorderBrush=art.B(art.ink),CornerRadius=new CornerRadius(5),HorizontalAlignment=HorizontalAlignment.Right,
                VerticalAlignment=VerticalAlignment.Top});
            label+="  Доступно обновление "+available.version;
        }
        settingsButton.Content=Center(image);Hint(settingsButton,label);
        System.Windows.Automation.AutomationProperties.SetName(settingsButton,label);
    }
    void UpdateStatus(){
        if(state.page==Screen.Home)UpdateSettingsBadge();
        if(closed || state.page!=Screen.Settings)return;
        if(foldedRelease!=null){
            foldedRelease.Text=downloading?"Загрузка":checking?"Проверка":available!=null?"Доступно":"v"+Release.Current;
        }
        if(!controls.ContainsKey("release"))return;
        releaseNote.Text=releaseStatus??(settings.checkUpdates?"Раз в сутки через GitHub":"Вручную через GitHub");
        Hint(releaseNote,releaseNote.Text);
        var action=controls["release"];
        SetText(action,downloading?"Загрузка":checking?"Проверяю":available!=null?"Обновить":"Проверить");
        action.IsEnabled=!checking && !downloading && !installing;
    }
    UIElement SystemOptions(){
        var startup=Toggle("startup","Запускать вместе с Codex",demo?demoStartup:Startup.Enabled,on=>{
            if(demo){demoStartup=on;return;}
            try{Startup.Set(on);}
            catch{state.notice="Не удалось изменить запуск вместе с Codex";Draw();}
        });
        Hint(startup,"После закрытия Desk ждет следующего запуска Codex\nОбе диктовки выключаются");
        var auto=Toggle("updates","Проверять обновления",settings.checkUpdates,on=>{
            settings.checkUpdates=on;
            if(!demo){
                SaveNow();
                if(!on && checking && updateRequest!=null)updateRequest.Cancel();
                ConfigureUpdates();
            }
            if(!checking && available==null)releaseStatus=null;
            UpdateStatus();
        });
        var action=ActionButton("release","Проверить",()=>{
            if(available==null)CheckRelease(true);else ConfirmUpdate();
        },null,false,32);
        action.Width=compact?95:106;
        releaseNote=Txt("",compact?10.5:11.8,art.tone);
        var line=Columns(-1,0);
        Put(line,Stack(Txt(versionLabel,13.5,null,500),Space(releaseNote,0,2,4)));
        Put(line,action,1);
        var body=Stack(Option("Запускать вместе с Codex",startup,38),Option("Проверять обновления",auto,38),Space(line,0,5,0,6));
        body.Children.Add(Support());
        UpdateStatus();
        return Glass(Space(body,compact?10:14,4,compact?10:14,4),19);
    }
    async void CheckRelease(bool manual){
        if(demo){releaseStatus="В демо сеть отключена";UpdateStatus();return;}
        if(closed || checking || downloading || installing || (!manual && !settings.checkUpdates))return;
        checking=true;releaseStatus="Проверяю GitHub…";UpdateStatus();
        var cancel=new CancellationTokenSource();updateRequest=cancel;
        settings.lastCheck=DateTime.UtcNow.Ticks;SaveSoon();
        try{
            var next=await Release.Latest(cancel.Token);
            if(closed || cancel.IsCancellationRequested)return;
            available=null;
            if(next==null)releaseStatus="Пока нет выпусков";
            else if(!next.NewerThan(Release.Current))releaseStatus="Установлена последняя версия";
            else if(!next.Compatible)releaseStatus="Нужна полная сборка "+next.version;
            else{available=next;releaseStatus="Доступна "+next.version+"  "+Math.Ceiling(next.length/1024d)+" КБ";}
        }catch(OperationCanceledException){releaseStatus=cancel.IsCancellationRequested?null:"GitHub не ответил";}
         catch(HttpRequestException){releaseStatus="Нет связи с GitHub";}
         catch{releaseStatus="Не удалось проверить подпись";}
        finally{checking=false;updateRequest=null;cancel.Dispose();UpdateStatus();}
    }
    void ConfirmUpdate(){
        if(available==null || downloading || installing || checking)return;
        var pending=available;
        var cancel=ActionButton("pick:cancel","Отмена",()=>DismissPicker(true),null,false,37);
        var confirm=ActionButton("pick:update","Обновить",()=>{
            DismissPicker(false);Install(pending);
        },null,true,37);
        string grant=GrantRenewal.Configured()?"\nПодтверди доступ Skydive в Windows\nПри отказе останется прежняя версия":"";
        var text=Stack(Para("Обновить до "+pending.version+"?",19,null,600),
            Space(Para("Скачаю "+Math.Ceiling(pending.length/1024d)+" КБ и перезапущу Desk\nДиктовка на время отключится\nCodex останется открыт"+grant,13,art.tone),0,9,0,15),
            Pair(cancel,confirm));
        ShowPicker("release",text,325,cancel,true);
    }
    async void Install(Release patch){
        if(demo || patch!=available || downloading || installing || closed)return;
        if(state.working!=Operation.None || voiceManager.Busy || changingKeys || reading){
            releaseStatus="Дождись завершения операции";UpdateStatus();return;
        }
        var cancel=new CancellationTokenSource();updateRequest=cancel;
        downloading=true;releaseStatus="Загружаю патч";UpdateStatus();
        try{
            var bytes=await patch.Download(cancel.Token);
            if(closed || cancel.IsCancellationRequested || state.page!=Screen.Settings || voiceManager.Busy ||
                changingKeys || state.working!=Operation.None || reading){releaseStatus="Установка отменена";return;}
            installing=true;stage.IsEnabled=false;releaseStatus="Проверяю патч";UpdateStatus();
            await Task.Run(()=>UpdateProcess.Prepare(patch,bytes,cancel.Token));
            allowPatchExit=true;
            Close();
        }catch(HttpRequestException){releaseStatus="Не удалось скачать патч";}
         catch(OperationCanceledException){releaseStatus="Загрузка отменена";}
         catch{releaseStatus="Установка не началась";}
        finally{
            if(!closed){installing=false;stage.IsEnabled=true;}
            updateRequest=null;downloading=false;cancel.Dispose();UpdateStatus();
        }
    }
    internal bool allowPatchExit;
}
}
