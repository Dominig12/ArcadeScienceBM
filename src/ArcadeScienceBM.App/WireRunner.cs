using ArcadeScienceBM.Core;
using Interceptor.Core.Actions;
using Interceptor.Core.Datasets;
using Interceptor.Sdk;

namespace ArcadeScienceBM.App;

internal sealed record WireView(string Message,string[] Colors);
internal sealed class WireRunner(InterceptorClient client,IProgress<WireView> progress)
{
    private async Task<DatasetRecord<ProblemComputerReading>> ReadAsync(CancellationToken ct)
    {
        var all=await client.GetDatasetAsync(DatasetKeys.ProblemComputer,ct);
        return all.Length==1?all[0]:throw new InvalidOperationException("Откройте ровно один ProblemComputer.");
    }
    private static string Fingerprint(ProblemComputerReading data)=>string.Join("|",
        (data.Task?.Pairs??[]).OrderBy(p=>p.Id).Select(p=>$"{p.Id}:{p.Color}"));
    private static void Check(DatasetRecord<ProblemComputerReading> r,ActionTarget target,string task)
    {
        if(r.Identity!=target.Identity||r.Generation!=target.Generation||r.Value.Screen!="game"||
            r.Value.CurrentGame!="wires"||Fingerprint(r.Value)!=task)
            throw new InvalidOperationException("Задача или игровое окно изменились.");
    }
    private async Task Send(Func<Task<ActionReceipt>> send,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result=await client.Actions.WaitAsync(await send(),ct);
        if(result.State!="dispatched")throw new InvalidOperationException("Действие не подтверждено: "+result.State);
    }
    public async Task RunAsync(CancellationToken ct)
    {
        var r=await ReadAsync(ct);
        if(r.Value.Screen!="game"||r.Value.CurrentGame!="wires"||r.Value.Task?.Pairs is not {} pairs)
            throw new InvalidOperationException("Откройте задачу «Провода» в игре.");
        var plan=WireSolver.Plan(pairs.Select(p=>new WirePair(p.Id,p.Color)));
        string task=Fingerprint(r.Value);
        var target=(await client.Actions.GetTargetsAsync(ct)).SingleOrDefault(t=>t.Identity==r.Identity&&
            t.Generation==r.Generation&&t.InterfaceName=="ProblemComputer")
            ??throw new InvalidOperationException("Нет авторизованного ProblemComputer.");
        var colors=pairs.Select(p=>p.Color).ToArray();
        Check(await ReadAsync(ct),target,task);
        progress.Report(new("Сброс текущих соединений",colors));
        await Send(()=>client.ResetProblemConnectionsAsync(target,ct),ct);
        for(int i=0;i<plan.Length;i++)
        {
            var move=plan[i];
            Check(await ReadAsync(ct),target,task);
            progress.Report(new($"Соединение {i/2+1}/{pairs.Length}: {move.Color} ({move.Side})",colors));
            await Send(()=>client.ClickProblemWireAsync(target,move.Side,move.Color,ct),ct);
        }
        var before=await ReadAsync(ct);
        Check(before,target,task);
        progress.Report(new("Подтверждение штатной кнопкой",colors));
        await Send(()=>client.SubmitProblemConnectionsAsync(target,ct),ct);
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            while(true)
            {
                var result=await ReadAsync(limit.Token);
                if(result.Identity!=target.Identity||result.Generation!=target.Generation)
                    throw new InvalidOperationException("Окно изменилось.");
                if(result.Revision>before.Revision&&result.Value.Screen=="result")
                {
                    progress.Report(new($"Результат: {result.Value.LastResult}; очки: {result.Value.LastPoints??0}. {result.Value.LastMessage}",colors));
                    return;
                }
                if(result.Value.Screen!="game"||Fingerprint(result.Value)!=task)
                    throw new InvalidOperationException("Задача изменилась до получения результата.");
                await Task.Delay(150,limit.Token);
            }
        }
        catch(OperationCanceledException) when(!ct.IsCancellationRequested)
        {throw new InvalidOperationException("Серверный результат не получен.");}
    }
}
