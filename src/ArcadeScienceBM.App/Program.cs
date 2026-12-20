using ArcadeScienceBM.Core;
using Interceptor.Sdk;
using System.Drawing;
using System.Windows.Forms;

namespace ArcadeScienceBM.App;

internal static class Program
{
    [STAThread] static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
internal sealed class BoardView : Control
{
    private string[] rows=Board.Empty().Rows;
    private static readonly Dictionary<char,Color> Colors=new()
    {
        ['I']=Color.Cyan,['O']=Color.Gold,['T']=Color.MediumPurple,['S']=Color.LimeGreen,
        ['Z']=Color.IndianRed,['J']=Color.RoyalBlue,['L']=Color.Orange
    };
    public BoardView(){DoubleBuffered=true;BackColor=Color.FromArgb(22,25,34);}
    public void ShowRows(string[] value){rows=value.ToArray();Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int cell=Math.Max(1,Math.Min(ClientSize.Width/10,ClientSize.Height/20));
        int x0=(ClientSize.Width-cell*10)/2,y0=(ClientSize.Height-cell*20)/2;
        using var empty=new SolidBrush(Color.FromArgb(36,42,55));
        for(int r=0;r<20;r++)for(int c=0;c<10;c++)
        {
            var rect=new Rectangle(x0+c*cell,y0+r*cell,Math.Max(1,cell-1),Math.Max(1,cell-1));
            if(Colors.TryGetValue(rows[r][c],out var color))
            {
                using var brush=new SolidBrush(color);
                e.Graphics.FillRectangle(brush,rect);
            }else e.Graphics.FillRectangle(empty,rect);
        }
    }
}
internal sealed class MainForm : Form
{
    private readonly BoardView board=new(){Dock=DockStyle.Fill};
    private readonly LocalGame local=new();
    private readonly System.Windows.Forms.Timer timer=new(){Interval=120};
    private readonly Label stats=new(){AutoSize=true,Text="Очки: 0"};
    private readonly Label status=new(){AutoSize=true,MaximumSize=new Size(310,0),Text="Локальный симулятор"};
    private readonly Button localStart=new(){Text="▶ Автоматика: локально",Width=280,Height=38};
    private readonly Button liveStart=new(){Text="▶ Автоматика: Interceptor",Width=280,Height=38};
    private readonly Button stop=new(){Text="■ Остановить",Width=280,Height=38};
    private readonly Button reset=new(){Text="Новая локальная партия",Width=280,Height=34};
    private readonly Button step=new(){Text="Один ход",Width=280,Height=34};
    private readonly CheckBox permission=new(){Text="Автоматизация разрешена владельцем сервера",AutoSize=true,MaximumSize=new Size(280,0)};
    private readonly TextBox endpoint=new(){Text="http://127.0.0.1:5000",Width=280};
    private readonly TextBox readKey=new(){UseSystemPasswordChar=true,Width=280};
    private readonly TextBox actionKey=new(){UseSystemPasswordChar=true,Width=280};
    private readonly Label settingsStatus=new(){AutoSize=true,MaximumSize=new Size(500,0)};
    private readonly Label wireStatus=new(){AutoSize=true,MaximumSize=new Size(600,0),Text="Откройте задачу «Провода» в игре."};
    private readonly FlowLayoutPanel wireColors=new(){AutoSize=true,WrapContents=true,MaximumSize=new Size(600,0)};
    private readonly Button wireStart=new(){Text="▶ Решить провода",Width=280,Height=38};
    private readonly Button wireStop=new(){Text="■ Остановить",Width=280,Height=38};
    private readonly ComboBox tetrisWindows=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=280,DropDownWidth=650};
    private readonly ComboBox problemWindows=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=560,DropDownWidth=680};
    private readonly Label tetrisDiscovery=new(){AutoSize=true,MaximumSize=new Size(280,0),Text="Выберите окно Interceptor."};
    private readonly Label problemDiscovery=new(){AutoSize=true,MaximumSize=new Size(560,0),Text="Выберите окно Interceptor."};
    private readonly Button refreshTetris=new(){Text="Обновить окна",Width=280,Height=30};
    private readonly Button refreshProblem=new(){Text="Обновить окна",Width=280,Height=30};
    private readonly System.Windows.Forms.Timer windowTimer=new(){Interval=2000};
    private readonly TabControl tabs=new(){Dock=DockStyle.Fill};
    private readonly CancellationTokenSource closing=new();
    private readonly bool managed=Environment.GetEnvironmentVariable("BM_TOOLS_MANAGED")=="1";
    private bool refreshing;
    private CancellationTokenSource? live;
    public MainForm()
    {
        Text="ArcadeScienceBM — игры Interceptor";
        MinimumSize=new Size(680,560);Size=new Size(760,680);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Padding=new Padding(12)};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,45));
        layout.Controls.Add(board,0,0);
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(10)};
        panel.Controls.Add(new Label{Text="TETRIS / AUTOPILOT",Font=new Font(Font.FontFamily,15,FontStyle.Bold),AutoSize=true});
        panel.Controls.Add(stats);panel.Controls.Add(status);
        panel.Controls.Add(localStart);panel.Controls.Add(step);panel.Controls.Add(reset);panel.Controls.Add(stop);
        panel.Controls.Add(new Label{Text="Окно игры",AutoSize=true});
        panel.Controls.Add(tetrisWindows);panel.Controls.Add(refreshTetris);panel.Controls.Add(tetrisDiscovery);
        panel.Controls.Add(liveStart);
        panel.Controls.Add(new Label{Text="Начните новую партию (счёт 0). Разрешение на автоматизацию — на вкладке «Подключение».",AutoSize=true,MaximumSize=new Size(280,0)});
        layout.Controls.Add(panel,1,0);
        var tetris=new TabPage("Тетрис");tetris.Controls.Add(layout);
        var wires=new TabPage("Провода");
        var wirePanel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(20)};
        wirePanel.Controls.Add(new Label{Text="PROBLEM COMPUTER / WIRES",AutoSize=true,Font=new Font(Font.FontFamily,15,FontStyle.Bold)});
        wirePanel.Controls.Add(new Label{Text="Окно Problem Computer",AutoSize=true});
        wirePanel.Controls.Add(problemWindows);wirePanel.Controls.Add(refreshProblem);wirePanel.Controls.Add(problemDiscovery);
        wirePanel.Controls.Add(wireStatus);wirePanel.Controls.Add(wireColors);
        wirePanel.Controls.Add(wireStart);wirePanel.Controls.Add(wireStop);
        wirePanel.Controls.Add(new Label{Text="Разрешение на автоматизацию — на вкладке «Подключение».",AutoSize=true});wires.Controls.Add(wirePanel);
        var settings=new TabPage("Подключение");
        var config=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(20)};
        foreach(var item in new (string Label,Control Input)[]{("Локальный API",endpoint),("ReadKey",readKey),("ActionKey",actionKey)})
        {config.Controls.Add(new Label{Text=item.Label,AutoSize=true});config.Controls.Add(item.Input);}
        config.Controls.Add(permission);
        var save=new Button{Text="Сохранить настройки",Width=280,Height=38};
        save.Click+=(_,_)=>TrySaveSettings();config.Controls.Add(save);config.Controls.Add(settingsStatus);
        settings.Controls.Add(config);
        tabs.TabPages.Add(tetris);tabs.TabPages.Add(wires);tabs.TabPages.Add(settings);Controls.Add(tabs);
        try
        {
            var saved=SettingsStore.Load();endpoint.Text=saved.Endpoint;readKey.Text=saved.ReadKey;actionKey.Text=saved.ActionKey;
            settingsStatus.Text=managed
                ?(saved.ActionKey.Length>0?"Подключение управляется InterceptorTGUI. Ключи переданы при запуске.":"Подключение управляется InterceptorTGUI. Только чтение: перезапустите сервис с доступом к действиям.")
                :"Ключи хранятся зашифрованными для текущего пользователя Windows.";
        }
        catch(Exception ex){settingsStatus.Text="Настройки недоступны: "+ex.Message;}
        save.Enabled=!managed;
        tetrisWindows.SelectedIndexChanged+=(_,_)=>UpdateButtons();
        problemWindows.SelectedIndexChanged+=(_,_)=>UpdateButtons();
        refreshTetris.Click+=async (_,_)=>await RefreshWindowsAsync(false);
        refreshProblem.Click+=async (_,_)=>await RefreshWindowsAsync(true);
        windowTimer.Tick+=async (_,_)=>await RefreshActiveTabAsync();
        tabs.SelectedIndexChanged+=async (_,_)=>await RefreshActiveTabAsync();
        foreach(var input in new[]{endpoint,readKey,actionKey})
            input.TextChanged+=(_,_)=>InvalidateWindows();
        Shown+=async (_,_)=>{windowTimer.Start();await RefreshActiveTabAsync();};
        wireStart.Click+=async (_,_)=>await StartWiresAsync();
        wireStop.Click+=(_,_)=>{live?.Cancel();wireStatus.Text="Остановка…";};
        timer.Tick+=(_,_)=>LocalStep();
        localStart.Click+=(_,_)=>{if(live is null){timer.Start();status.Text="Локальная автоматика";UpdateButtons();}};
        step.Click+=(_,_)=>LocalStep();
        reset.Click+=(_,_)=>{timer.Stop();local.Reset();RenderLocal();UpdateButtons();};
        stop.Click+=(_,_)=>{timer.Stop();live?.Cancel();status.Text=live is null?"Автоматика выключена":"Остановка…";UpdateButtons();};
        permission.CheckedChanged+=(_,_)=>UpdateButtons();
        liveStart.Click+=async (_,_)=>await StartLiveAsync();
        FormClosing+=(_,_)=>{timer.Stop();windowTimer.Stop();closing.Cancel();live?.Cancel();if(!managed)TrySaveSettings();};
        local.Reset();RenderLocal();UpdateButtons();
    }
    private void RenderLocal()
    {
        board.ShowRows(local.Visible());
        stats.Text=$"Очки: {local.Score}   Линии: {local.Lines}\nУровень: {local.Level}   Следующая: {local.Next}";
        if(local.GameOver){status.Text="Локальная партия завершена";timer.Stop();}
    }
    private void LocalStep()
    {
        if(live is not null)return;
        local.Step();RenderLocal();UpdateButtons();
    }
    private void UpdateButtons()
    {
        bool running=live is not null;
        localStart.Enabled=!running&&!timer.Enabled&&!local.GameOver;
        reset.Enabled=!running;step.Enabled=!running&&!timer.Enabled&&!local.GameOver;
        stop.Enabled=running||timer.Enabled;
        endpoint.Enabled=readKey.Enabled=actionKey.Enabled=!running&&!managed;
        tetrisWindows.Enabled=problemWindows.Enabled=!running;
        refreshTetris.Enabled=refreshProblem.Enabled=!running&&!refreshing;
        permission.Enabled=!running&&!string.IsNullOrWhiteSpace(actionKey.Text);
        liveStart.Enabled=!running&&!timer.Enabled&&permission.Checked&&tetrisWindows.SelectedItem is GameWindowChoice{CanStart:true};
        wireStart.Enabled=!running&&!timer.Enabled&&permission.Checked&&problemWindows.SelectedItem is GameWindowChoice{CanStart:true};
        wireStop.Enabled=running;
    }
    private void InvalidateWindows()
    {
        tetrisWindows.Items.Clear();problemWindows.Items.Clear();
        tetrisDiscovery.Text=problemDiscovery.Text="Настройки изменились. Обновите список окон.";
        UpdateButtons();
    }
    private Task RefreshActiveTabAsync()=>tabs.SelectedIndex switch
    {
        0=>RefreshWindowsAsync(false),
        1=>RefreshWindowsAsync(true),
        _=>Task.CompletedTask
    };
    private async Task RefreshWindowsAsync(bool wires)
    {
        var picker=wires?problemWindows:tetrisWindows;
        var label=wires?problemDiscovery:tetrisDiscovery;
        if(refreshing||live is not null||closing.IsCancellationRequested||picker.DroppedDown)return;
        var config=CurrentSettings();
        if(string.IsNullOrWhiteSpace(config.ReadKey))
        {
            label.Text="Укажите ReadKey во вкладке подключения или запустите приложение из Interceptor.";
            return;
        }
        refreshing=true;UpdateButtons();
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var http=Connect(config);
            var client=new InterceptorClient(http,config.ReadKey,string.IsNullOrWhiteSpace(config.ActionKey)?null:config.ActionKey);
            var list=await GameWindows.DiscoverAsync(client,wires,timeout.Token);
            if(closing.IsCancellationRequested||live is not null||config!=CurrentSettings()||picker.DroppedDown)return;
            var selected=(picker.SelectedItem as GameWindowChoice)?.Id;
            if(!picker.Items.Cast<GameWindowChoice>().SequenceEqual(list.Choices))
            {
                picker.BeginUpdate();
                try
                {
                    picker.Items.Clear();
                    picker.Items.AddRange(list.Choices);
                    picker.SelectedIndex=Array.FindIndex(list.Choices,c=>c.Id==selected);
                }
                finally{picker.EndUpdate();}
            }
            label.Text=list.Status;
            if(selected is not null&&picker.SelectedIndex<0)
                label.Text="Выбранное окно больше недоступно. Выберите окно заново. "+list.Status;
        }
        catch(Exception ex)
        {
            if(!closing.IsCancellationRequested&&live is null&&config==CurrentSettings())
            {
                picker.Items.Clear();
                label.Text=ex switch
                {
                    OperationCanceledException=>"Interceptor не ответил вовремя. Проверьте, запущен ли хост.",
                    System.Net.Http.HttpRequestException{StatusCode:System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden}
                        =>"ReadKey отклонён. Проверьте ключ подключения.",
                    _=>"Не удалось получить окна: "+ex.Message
                };
            }
        }
        finally{refreshing=false;if(!closing.IsCancellationRequested&&!IsDisposed)UpdateButtons();}
    }

    private ConnectionSettings CurrentSettings()=>new(endpoint.Text.Trim(),readKey.Text.Trim(),actionKey.Text.Trim());
    private void TrySaveSettings()
    {
        try{SettingsStore.Save(CurrentSettings());settingsStatus.Text="Сохранено (Windows DPAPI).";}
        catch(Exception ex){settingsStatus.Text="Ошибка сохранения: "+ex.Message;}
    }
    private static HttpClient Connect(ConnectionSettings config)
    {
        if(string.IsNullOrWhiteSpace(config.ReadKey))
            throw new InvalidOperationException("Укажите ReadKey во вкладке подключения.");
        return new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false})
        {BaseAddress=new Uri(config.Endpoint),Timeout=TimeSpan.FromSeconds(10)};
    }
    private async Task StartWiresAsync()
    {
        if(live is not null||!permission.Checked||problemWindows.SelectedItem is not GameWindowChoice{CanStart:true} choice)return;
        var cts=new CancellationTokenSource();live=cts;UpdateButtons();
        wireStatus.Text="Подключение…";wireColors.Controls.Clear();
        try
        {
            var config=CurrentSettings();SettingsStore.Save(config);
            using var http=Connect(config);
            var client=new InterceptorClient(http,config.ReadKey,config.ActionKey);
            var progress=new Progress<WireView>(v=>
            {
                if(IsDisposed||live!=cts||cts.IsCancellationRequested)return;
                wireStatus.Text=v.Message;
                if(!wireColors.Controls.Cast<Control>().Select(c=>c.Text).SequenceEqual(v.Colors))
                {
                    wireColors.Controls.Clear();
                    foreach(var color in v.Colors)
                        wireColors.Controls.Add(new Label{Text=color,AutoSize=false,Width=88,Height=32,TextAlign=ContentAlignment.MiddleCenter,
                            BackColor=Color.FromName(color),ForeColor=color is "yellow" or "cyan" or "orange"?Color.Black:Color.White});
                }
            });
            await Task.Run(()=>new WireRunner(client,choice.Id,progress).RunAsync(cts.Token),cts.Token);
        }
        catch(OperationCanceledException) when(cts.IsCancellationRequested){if(!IsDisposed)wireStatus.Text="Остановлено";}
        catch(Exception ex){if(!IsDisposed)wireStatus.Text="Остановлено: "+ex.Message;}
        finally{live=null;cts.Dispose();if(!IsDisposed&&!closing.IsCancellationRequested){UpdateButtons();await RefreshActiveTabAsync();}}
    }
    private async Task StartLiveAsync()
    {
        if(live is not null||!permission.Checked||tetrisWindows.SelectedItem is not GameWindowChoice{CanStart:true} choice)return;
        timer.Stop();
        var cts=new CancellationTokenSource();live=cts;UpdateButtons();
        status.Text="Подключение к InterceptorTGUI…";
        try
        {
            var config=CurrentSettings();
            SettingsStore.Save(config);
            using var http=Connect(config);
            var client=new InterceptorClient(http,config.ReadKey,config.ActionKey);
            var progress=new Progress<LiveView>(v=>
            {
                if(IsDisposed||live!=cts||cts.IsCancellationRequested)return;
                board.ShowRows(v.Rows);stats.Text=$"Очки: {v.Score}   Линии: {v.Lines}\nУровень: {v.Level}   Следующая: {v.Next}";
                status.Text=v.Status;
            });
            await Task.Run(()=>new LiveRunner(client,choice.Id,progress).RunAsync(cts.Token),cts.Token);
            status.Text="Автоматика выключена";
        }
        catch(OperationCanceledException) when(cts.IsCancellationRequested){if(!IsDisposed)status.Text="Автоматика выключена";}
        catch(Exception ex){if(!IsDisposed)status.Text="Остановлено: "+ex.Message;}
        finally
        {
            live=null;cts.Dispose();if(!IsDisposed&&!closing.IsCancellationRequested){UpdateButtons();await RefreshActiveTabAsync();}
        }
    }
}

