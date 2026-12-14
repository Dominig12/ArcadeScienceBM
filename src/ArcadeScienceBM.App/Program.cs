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
    private CancellationTokenSource? live;
    public MainForm()
    {
        Text="ArcadeScienceBM — Tetris";
        MinimumSize=new Size(680,560);Size=new Size(760,680);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Padding=new Padding(12)};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,45));
        layout.Controls.Add(board,0,0);
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(10)};
        panel.Controls.Add(new Label{Text="TETRIS / AUTOPILOT",Font=new Font(Font.FontFamily,15,FontStyle.Bold),AutoSize=true});
        panel.Controls.Add(stats);panel.Controls.Add(status);
        panel.Controls.Add(localStart);panel.Controls.Add(step);panel.Controls.Add(reset);panel.Controls.Add(stop);
        panel.Controls.Add(new Label{Text="InterceptorTGUI (локальный API)",AutoSize=true,Margin=new Padding(3,18,3,3)});
        panel.Controls.Add(endpoint);panel.Controls.Add(permission);panel.Controls.Add(liveStart);
        panel.Controls.Add(new Label{Text="Начните новую партию в игре, затем включите автоматику. Ключи берутся из переменных окружения.",AutoSize=true,MaximumSize=new Size(280,0)});
        layout.Controls.Add(panel,1,0);Controls.Add(layout);
        timer.Tick+=(_,_)=>LocalStep();
        localStart.Click+=(_,_)=>{if(live is null){timer.Start();status.Text="Локальная автоматика";UpdateButtons();}};
        step.Click+=(_,_)=>LocalStep();
        reset.Click+=(_,_)=>{timer.Stop();local.Reset();RenderLocal();UpdateButtons();};
        stop.Click+=(_,_)=>{timer.Stop();live?.Cancel();status.Text=live is null?"Автоматика выключена":"Остановка…";UpdateButtons();};
        permission.CheckedChanged+=(_,_)=>UpdateButtons();
        liveStart.Click+=async (_,_)=>await StartLiveAsync();
        FormClosing+=(_,_)=>{timer.Stop();live?.Cancel();};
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
        permission.Enabled=endpoint.Enabled=!running;
        liveStart.Enabled=!running&&!timer.Enabled&&permission.Checked;
    }
    private async Task StartLiveAsync()
    {
        if(live is not null||!permission.Checked)return;
        timer.Stop();
        var cts=new CancellationTokenSource();live=cts;UpdateButtons();
        status.Text="Подключение к InterceptorTGUI…";
        try
        {
            string read=Environment.GetEnvironmentVariable("Interceptor__ReadKey")??throw new InvalidOperationException("Нет Interceptor__ReadKey.");
            string action=Environment.GetEnvironmentVariable("Interceptor__ActionKey")??throw new InvalidOperationException("Нет Interceptor__ActionKey.");
            using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false})
            {BaseAddress=new Uri(endpoint.Text.Trim()),Timeout=Timeout.InfiniteTimeSpan};
            var client=new InterceptorClient(http,read,action);
            var progress=new Progress<LiveView>(v=>
            {
                if(IsDisposed||live!=cts||cts.IsCancellationRequested)return;
                board.ShowRows(v.Rows);stats.Text=$"Очки: {v.Score}   Линии: {v.Lines}\nУровень: {v.Level}   Следующая: {v.Next}";
                status.Text=v.Status;
            });
            await Task.Run(()=>new LiveRunner(client,progress).RunAsync(cts.Token),cts.Token);
            status.Text="Автоматика выключена";
        }
        catch(OperationCanceledException) when(cts.IsCancellationRequested){if(!IsDisposed)status.Text="Автоматика выключена";}
        catch(Exception ex){if(!IsDisposed)status.Text="Остановлено: "+ex.Message;}
        finally
        {
            live=null;cts.Dispose();if(!IsDisposed)UpdateButtons();
        }
    }
}
