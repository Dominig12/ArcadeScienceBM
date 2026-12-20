using Interceptor.Core;
using Interceptor.Core.Actions;
using Interceptor.Core.Datasets;
using Interceptor.Sdk;
using System.Net;

namespace ArcadeScienceBM.App;

// WindowKey is a TGUI slot, not a unique identifier. Never use it to route actions.
// A reset/reuse of a slot is a new generation and requires a new selection.
internal sealed record GameWindowId(StreamIdentity Identity,long Generation)
{
    public static GameWindowId From<T>(DatasetRecord<T> record)=>new(record.Identity,record.Generation);
    public bool Matches(ActionTarget target)=>target.Identity==Identity&&target.Generation==Generation;
    public bool Matches<T>(DatasetRecord<T> record)=>record.Identity==Identity&&record.Generation==Generation;
    public DatasetRecord<T>? Find<T>(IEnumerable<DatasetRecord<T>> records)=>records.SingleOrDefault(r=>Matches(r));
}

internal sealed record GameWindowChoice(GameWindowId Id,string Label,bool CanStart)
{
    public override string ToString()=>Label;
}
internal sealed record GameWindowList(GameWindowChoice[] Choices,string Status);

internal static class GameWindows
{
    // Match by complete stream identity AND generation; a listener in another
    // window (even with the same TGUI slot) must never authorize this dataset.
    public static ActionTarget? Target(GameWindowId id,IEnumerable<ActionTarget> targets,bool wires)
        =>targets.SingleOrDefault(t=>id.Matches(t)&&(wires
            ?t.InterfaceName=="ProblemComputer"&&t.Actions.Contains("reset_connections")
                &&t.Actions.Contains("click_wire")&&t.Actions.Contains("submit_connections")
            :t.InterfaceName is ("ArcadeTetris" or "NtosTetris")&&t.Actions.Contains("move")));

    private static string ShortId(GameWindowId id)
    {
        static string Tail(string value)=>value.Length<=12?value:value[^12..];
        return $"{Tail(id.Identity.SessionId)}/{Tail(id.Identity.StreamId)} · g{id.Generation}";
    }
    private static GameWindowChoice Option(GameWindowId id,ActionTarget? target,string fallback,string detail,bool ready)
        =>new(id,$"{target?.InterfaceName??fallback} · {detail} · [{target?.WindowKey??"?"}] · {ShortId(id)}"+
            (target is null?" · только чтение / нет listener":""),target is not null&&ready);

    public static GameWindowChoice[] Wires(IEnumerable<DatasetRecord<ProblemComputerReading>> records,ActionTarget[] targets)
        =>records.Select(r=>
        {
            var id=GameWindowId.From(r);
            var d=r.Value;
            bool ready=d.Screen=="game"&&d.CurrentGame=="wires"&&d.Task?.Pairs is {Length:>0};
            string detail=d.Screen switch
            {
                "game"=>$"{d.CurrentGame} / {d.Difficulty}"+(ready?" / "+string.Join(",",d.Task!.Pairs!.Select(p=>p.Color)):""),
                "result"=>"результат",
                "menu"=>"меню",
                _=>"ожидание данных"
            };
            return Option(id,Target(id,targets,true),"ProblemComputer",detail,ready);
        }).OrderBy(o=>o.Label,StringComparer.Ordinal).ToArray();

    public static GameWindowChoice[] Tetris(IEnumerable<DatasetRecord<TetrisReading>> records,ActionTarget[] targets)
        =>records.Select(r=>
        {
            var id=GameWindowId.From(r);
            var d=r.Value.Display;
            string detail=d is null?"ожидание поля":d.GameOver==true?"партия завершена":d.Paused==true?"пауза":"поле доступно";
            return Option(id,Target(id,targets,false),"Tetris",detail,true);
        }).OrderBy(o=>o.Label,StringComparer.Ordinal).ToArray();

    public static async Task<GameWindowList> DiscoverAsync(InterceptorClient client,bool wires,CancellationToken ct)
    {
        ActionTarget[] targets=[];
        string? warning=null;
        if(!client.CanSubmitActions)
            warning="Нет ActionKey. При запуске из Interceptor включите доступ к действиям.";
        else
        {
            try{targets=await client.Actions.GetTargetsAsync(ct);}
            catch(HttpRequestException ex) when(ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {warning="ActionKey отклонён. Проверьте доступ к действиям.";}
            catch(HttpRequestException ex) when(ex.StatusCode is HttpStatusCode.NotFound)
            {warning="API действий недоступен. Проверьте версию и настройки Interceptor.";}
        }
        var choices=wires
            ?Wires(await client.GetDatasetAsync(DatasetKeys.ProblemComputer,ct),targets)
            :Tetris(await client.GetDatasetAsync(DatasetKeys.Tetris,ct),targets);
        string status=choices.Length==0
            ?"Нет открытых окон. Откройте нужную игру и проверьте, что её модуль разрешён в Interceptor."
            :$"Окон: {choices.Length}; готовых к запуску: {choices.Count(c=>c.CanStart)}. Выберите нужное окно.";
        if(warning is not null)status+=" "+warning;
        else if(choices.Length>0&&choices.All(c=>!c.CanStart))
            status+=wires?" Откройте задачу «Провода» в доступном для управления окне.":" Проверьте активный listener действий.";
        return new(choices,status);
    }
}
