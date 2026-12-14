using ArcadeScienceBM.Core;
using Interceptor.Core.Actions;
using Interceptor.Core.Datasets;
using Interceptor.Sdk;

namespace ArcadeScienceBM.App;

public sealed record LiveView(string[] Rows,int Score,int Lines,int Level,string? Next,string Status);

// Only native movement controls. A game must be started by the operator.
// Any unexpected lock, ambiguous board, stale data, window change or command error stops the bot.
public sealed class LiveRunner(InterceptorClient client,IProgress<LiveView> progress)
{
    private DatasetCacheView<TetrisReading>? latest;
    private readonly Solver solver=new();
    private async Task PumpAsync(CancellationToken ct)
    {
        await foreach(var view in client.WatchDatasetCacheAsync(DatasetKeys.Tetris,ct))
            Volatile.Write(ref latest,view);
    }
    private DatasetRecord<TetrisReading>? Read()
    {
        var view=Volatile.Read(ref latest);
        if(view is null||!view.IsSynchronized)return null;
        if(view.Records.Count>1)throw new InvalidOperationException("Оставьте открытым только один тетрис.");
        return view.Records.SingleOrDefault();
    }
    private void Display(TetrisDisplay d,string status)
    {
        if(d.Board is {} rows)progress.Report(new(rows,d.Score??0,d.Lines??0,d.Level??1,d.NextPiece,status));
    }
    private static bool Complete(TetrisDisplay? d)=>d is {Board:not null,Score:not null,Lines:not null,Level:not null,Paused:false,GameOver:false};
    private async Task<DatasetRecord<TetrisReading>> WaitAsync(long revision,ActionTarget? target,
        Func<TetrisDisplay,bool> predicate,TimeSpan timeout,CancellationToken ct,Task pump)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            while(true)
            {
                limit.Token.ThrowIfCancellationRequested();
                if(pump.IsCompleted){await pump;throw new InvalidOperationException("Поток данных завершён.");}
                var r=Read();
                if(target is not null&&(r is null||r.Identity!=target.Identity||r.Generation!=target.Generation))
                    throw new InvalidOperationException("Игровое окно изменилось или связь потеряна.");
                if(r is not null&&r.Revision>revision&&r.Value.Display is {} d)
                {
                    Display(d,"Ожидание подтверждения состояния");
                    if(d.GameOver==true&&target is not null)throw new InvalidOperationException("Партия завершена.");
                    if(d.Paused==true&&target is not null)throw new InvalidOperationException("Игра поставлена на паузу.");
                    if(Complete(d)&&predicate(d))return r;
                }
                await Task.Delay(25,limit.Token);
            }
        }
        catch(OperationCanceledException) when(!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("Не удалось однозначно подтвердить игровое состояние. Автоматика остановлена.");
        }
    }
    public async Task RunAsync(CancellationToken ct)
    {
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var pump=PumpAsync(lifetime.Token);
        try
        {
            var fixedBoard=Board.Empty();
            var r=await WaitAsync(-1,null,d=>d.Score==0&&d.Lines==0&&fixedBoard.ExtractActive(d.Board!) is not null,
                TimeSpan.FromSeconds(10),ct,pump);
            var targets=await client.Actions.GetTargetsAsync(ct);
            var target=targets.SingleOrDefault(t=>t.Identity==r.Identity&&t.Generation==r.Generation
                &&t.InterfaceName is ("ArcadeTetris" or "NtosTetris")&&t.Actions.Contains("move"))
                ??throw new InvalidOperationException("Нет авторизованного активного интерфейса тетриса.");
            while(true)
            {
                ct.ThrowIfCancellationRequested();
                // Re-read a newer complete frame before choosing the next input.
                var current=Read();
                if(current is null||current.Identity!=target.Identity||current.Generation!=target.Generation)
                    throw new InvalidOperationException("Игровое окно изменилось.");
                if(current.Revision>r.Revision)r=current;
                var d=r.Value.Display;
                if(!Complete(d))throw new InvalidOperationException("Поле недоступно, игра остановлена или на паузе.");
                var active=fixedBoard.ExtractActive(d!.Board!)??throw new InvalidOperationException("Активная фигура не определена.");
                char? next=d.NextPiece is {Length:1} s&&Rules.Kinds.Contains(s[0])?s[0]:null;
                var plan=solver.Plan(fixedBoard,active,next)??throw new InvalidOperationException("Нет допустимого хода.");
                // One atomic browser event-loop turn for a complete placement where supported.
                // Keep the legacy single input path for older hosts and longer plans.
                if(target.Actions.Contains("move_sequence")&&plan.Commands.Length<=24)
                {
                    var simulated=active;
                    foreach(var key in plan.Commands.SkipLast(1))
                        simulated=Rules.Move(fixedBoard,simulated,key)??throw new InvalidOperationException("Недопустимый план.");
                    var landing=Rules.Drop(fixedBoard,simulated);
                    string sequence=string.Concat(plan.Commands.Select(k=>k switch{"left"=>"L","right"=>"R","rotate"=>"U","drop"=>"D",_=>throw new InvalidOperationException("Неверная команда.")}));
                    int[] Encode(Pose p)=>p.Cells.Select(c=>c.R*10+c.C).ToArray();
                    Display(d,"Автоматика: "+sequence);
                    ct.ThrowIfCancellationRequested();
                    var batch=await client.Actions.SubmitAsync(target,"move_sequence",new{@fixed=string.Concat(fixedBoard.Rows),active=Encode(active),kind=active.Kind.ToString(),keys=sequence,landing=Encode(landing)},ct);
                    batch=await client.Actions.WaitAsync(batch,ct);
                    if(batch.State=="rejected")
                    {
                        // A rejected, unexecuted plan may be recomputed from a newer frame.
                        // Never replay an unknown or partially applied sequence.
                        r=await WaitAsync(r.Revision,target,frame=>frame.Score==d.Score&&frame.Lines==d.Lines&&
                            fixedBoard.ExtractActive(frame.Board!) is not null,TimeSpan.FromSeconds(2),ct,pump);
                        continue;
                    }
                    if(batch.State!="dispatched")throw new InvalidOperationException("Последовательность не подтверждена: "+batch.State);
                    int score=d.Score!.Value+Rules.ScoreDelta(plan.Lines,d.Level!.Value);
                    int lines=d.Lines!.Value+plan.Lines;
                    r=await WaitAsync(r.Revision,target,frame=>frame.Score==score&&frame.Lines==lines&&
                        plan.Board.ExtractActive(frame.Board!) is {} p&&(next is null||p.Kind==next),TimeSpan.FromSeconds(2),ct,pump);
                    fixedBoard=plan.Board;
                    continue;
                }
                string command=plan.Commands[0];
                Display(d,"Автоматика: "+command);
                Pose? expected=command=="drop"?null:Rules.Move(fixedBoard,active,command);
                if(command!="drop"&&expected is null)throw new InvalidOperationException("Недопустимый ход.");
                // Never send another command until the current receipt and rendered result are reconciled.
                ct.ThrowIfCancellationRequested();
                var receipt=await client.MoveTetrisAsync(target,command,ct);
                receipt=await client.Actions.WaitAsync(receipt,ct);
                if(receipt.State!="dispatched")throw new InvalidOperationException("Команда не подтверждена: "+receipt.State);
                if(command=="drop")
                {
                    var predicted=plan.Board;
                    int expectedScore=d.Score!.Value+Rules.ScoreDelta(plan.Lines,d.Level!.Value);
                    int expectedLines=d.Lines!.Value+plan.Lines;
                    r=await WaitAsync(r.Revision,target,frame=>frame.Score==expectedScore&&frame.Lines==expectedLines
                        &&predicted.ExtractActive(frame.Board!) is {} p&&(next is null||p.Kind==next),
                        TimeSpan.FromSeconds(2),ct,pump);
                    fixedBoard=predicted;
                }
                else
                {
                    r=await WaitAsync(r.Revision,target,frame=>frame.Score==d.Score&&frame.Lines==d.Lines
                        &&fixedBoard.ExtractActive(frame.Board!) is {} p&&Rules.SameOrFallen(expected!,p),
                        TimeSpan.FromSeconds(2),ct,pump);
                }
            }
        }
        finally
        {
            lifetime.Cancel();
            try{await pump;}catch(OperationCanceledException) when(lifetime.IsCancellationRequested){}
        }
    }
}
