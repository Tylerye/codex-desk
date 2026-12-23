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
    readonly DispatcherTimer releaseTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(30)};
    CancellationTokenSource updateRequest;
    static readonly string versionLabel="Версия "+Release.Current;
    internal static bool CheckDue(long previous,long now){
        return previous<=0 || previous>now || now-previous>=TimeSpan.TicksPerDay;
    }
    long lastClient;
    void ConfigureUpdates(){
        if(demo)return;
        releaseTimer.Stop();
        releaseTimer.Tick-=ScheduledCheck;
        if(!settings.checkUpdates)return;
        releaseTimer.Tick+=ScheduledCheck;releaseTimer.Start();
        lastClient=ClientWindow.RunningSince();CheckRelease(false);
    }
    void ScheduledCheck(object sender,EventArgs args){
        if(closed || !settings.checkUpdates || checking || installing || downloading)return;
        long client=ClientWindow.RunningSince();
        if(Startup.ShouldStart(lastClient,client) || CheckDue(settings.lastCheck,DateTime.UtcNow.Ticks))CheckRelease(false);
        if(client!=0)lastClient=client;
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
        releaseNote.Text=releaseStatus??(settings.checkUpdates?"При запуске и раз в сутки":"Вручную через GitHub");
        Hint(releaseNote,releaseNote.Text);
        var action=controls["release"];
        SetText(action,downloading?"Загрузка":checking?"Проверяю":available!=null?"Обновить":"Проверить");
        action.IsEnabled=!checking && !downloading && !installing;
    }
    void LauncherChanged(bool on){
        if(demo){demoStartup=on;return;}
        try{
            if(on && Startup.NeedsRepair()){
                Draw("startup");
                var cancel=ActionButton("pick:cancel","Отмена",()=>DismissPicker(true),null,false,37);
                var repair=ActionButton("pick:repair","Исправить",()=>{
                    DismissPicker(false);
                    try{Startup.Repair();state.notice="Автозапуск восстановлен";}
                    catch{state.notice="Проверь ярлык и права на папку автозагрузки";}
                    Draw("startup");
                },null,true,37);
                ShowPicker("startup",Stack(Para("Исправить автозапуск?",18,null,600),
                    Space(Para("Прежняя копия Desk не найдена\nСохранить ярлык и запускать эту копию?",13,art.tone),0,10,0,14),
                    Pair(cancel,repair)),320,cancel,true);
                return;
            }
            Startup.Set(on);
            Stage(on?"Ярлык создан — проверь автозагрузку Windows":"Автозапуск выключен");
            return;
        }catch(UnauthorizedAccessException){state.notice="Нет доступа к папке автозагрузки";}
        catch(OtherLauncher){state.notice="Отключи автозапуск в другой копии Desk, выйди из нее и включи здесь";}
        catch(IOException){state.notice="Проверь путь и параметры ярлыка Codex Desk в автозагрузке";}
        catch{state.notice="Windows не удалось сохранить или прочитать ярлык";}
        Draw("startup");
    }
    UIElement SystemOptions(){
        var startup=Toggle("startup","Запускать вместе с Codex",demo?demoStartup:Startup.Enabled,LauncherChanged);
        Hint(startup,"После выхода Desk ждет следующего запуска Codex");
        var minimize=Toggle("trayMin","Сворачивать в трей",!settings.minimizeToTaskbar,on=>{settings.minimizeToTaskbar=!on;SaveSoon();});
        var close=Toggle("trayClose","Крестик скрывает в трей",!settings.exitOnClose,on=>{settings.exitOnClose=!on;RedrawOption("trayClose");});
        var hidden=Toggle("trayStart","Автозапуск в трее",!settings.showOnStartup,on=>{settings.showOnStartup=!on;SaveSoon();});
        Hint(close,"Диктовка продолжит работать\nДля выхода открой меню значка в трее");
        Hint(hidden,"Только при запуске вместе с Codex");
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
        Hint(auto,"Проверяем GitHub при запуске Desk или Codex и раз в сутки\nУстанавливаем только с твоего согласия");
        var action=ActionButton("release","Проверить",()=>{
            if(available==null)CheckRelease(true);else ConfirmUpdate();
        },null,false,32);
        action.Width=compact?95:106;
        releaseNote=Txt("",compact?10.5:11.8,art.tone);
        var line=Columns(-1,0);
        Put(line,Stack(Txt(versionLabel,13.5,null,500),Space(releaseNote,0,2,4)));
        Put(line,action,1);
        var body=Stack(Option("Запускать вместе с Codex",startup,38),
            Option("Автозапуск в трее",hidden,38),Option("Сворачивать в трей",minimize,38),
            Option("Крестик скрывает в трей",close,38),
            Space(new Border{Height=1,Background=art.B(art.edge)},0,7,0,6),
            Space(Txt("Интервал проверки лимитов",compact?13:14,null,500),0,4,0,6),
            Space(ChoiceRow("interval:",new[]{"1 мин","2 мин","3 мин","5 мин"},Array.IndexOf(Intervals,settings.Minutes),i=>{
                settings.pollMinutes=Intervals[i];
                ApplyInterval();RedrawOption("interval:"+i);
            }),0,0,0,4),
            Option("Проверять обновления",auto,38),Space(line,0,5,0,6));
        UpdateStatus();
        return SettingsBody(body);
    }
    async void CheckRelease(bool manual){
        if(demo){releaseStatus="В демо сеть отключена";UpdateStatus();return;}
        if(closed || checking || downloading || installing || (!manual && !settings.checkUpdates))return;
        checking=true;releaseStatus="Проверяю GitHub";UpdateStatus();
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
        }catch(InvalidDataException ex){releaseStatus=ex.Message=="runtime"?"Нужна полная сборка — проверь движок":"Не удалось проверить патч";}
         catch(HttpRequestException){releaseStatus="Не удалось скачать патч";}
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
