using Interceptor.Sdk;
using System.Net;
using System.Net.Http.Json;
using ArcadeScienceBM.App;
using Interceptor.Core;
using Interceptor.Core.Actions;
using Interceptor.Core.Datasets;
using ArcadeScienceBM.Core;
static void Check(bool condition,string message)
{
    if(!condition)throw new Exception(message);
}
var empty=Board.Empty();
foreach(char kind in Rules.Kinds)
{
    var p=Rules.Spawn(kind,1);
    Check(empty.Fits(p),"spawn "+kind);
    Check(empty.ExtractActive(empty.Overlay(p)) is {} observed&&Rules.Key(observed)==Rules.Key(p),"extract "+kind);
    var placements=new Solver().Enumerate(empty,p);
    Check(placements.Count>0,"enumeration "+kind);
    foreach(var placement in placements)
    {
        var moved=p;
        foreach(var key in placement.Commands.SkipLast(1))
            moved=Rules.Move(empty,moved,key)??throw new Exception("Unreachable move");
        var landed=Rules.Drop(empty,moved);
        var result=empty.Lock(landed);
        Check(result.Board.Rows.SequenceEqual(placement.Board.Rows),"simulation mismatch");
    }
}
var almost=new Board(Enumerable.Repeat("..........",19).Append("JJJJJJ...."));
var horizontal=Rules.Shift(Rules.Spawn('I',1),0,3);
var cleared=almost.Lock(Rules.Drop(almost,horizontal));
Check(cleared.Lines==1&&cleared.Board.Rows.All(r=>r==".........."),"line clear");
Check(Rules.ScoreDelta(4,2)==1620,"BlueMoon score");
Check(empty.ExtractActive(Enumerable.Repeat("..........",20).ToArray()) is null,"no active");
var occupied=new Board(Enumerable.Repeat("..........",19).Append("J........."));
Check(occupied.ExtractActive(empty.Overlay(Rules.Spawn('I',1))) is null,"fixed mismatch");
Check(Rules.SameOrFallen(Rules.Spawn('T',1),Rules.Spawn('T',3)),"gravity reconciliation");
Check(!Rules.SameOrFallen(Rules.Spawn('T',1),Rules.Shift(Rules.Spawn('T',3),0,1)),"unexpected lateral move");
var game=new LocalGame(42);game.Reset();
for(int i=0;i<250&&!game.GameOver;i++)game.Step();
Check(game.Pieces>=50&&game.Lines>0,"seeded smoke simulation");
Console.WriteLine($"Passed; simulation pieces={game.Pieces} lines={game.Lines} score={game.Score}");

var wires=WireSolver.Plan([new(5,"red"),new(1,"cyan")]);
Check(wires.Length==4&&wires[0]==new WireClick("left","red")&&wires[1]==new WireClick("right","red")&&wires[3]==new WireClick("right","cyan"),"wire pairs");
try{WireSolver.Plan([new(1,"red"),new(2,"red")]);throw new Exception("duplicate colors accepted");}catch(InvalidOperationException){}
Console.WriteLine("Wire tests passed.");


// Two windows can have the same TGUI slot and even the same stream ID in
// different sessions. Selection and subsequent routing use the full tuple.
var idA=new StreamIdentity("capture","session-a","stream");
var idB=new StreamIdentity("capture","session-b","stream");
var reading=new ProblemComputerReading("game","wires","Hard",null,3,5,null,null,null,
    new ProblemTask(null,null,null,[new ProblemWire(1,"red"),new ProblemWire(2,"cyan")]));
var a=new DatasetRecord<ProblemComputerReading>("games","problem-computer",1,idA,1,1,null,reading);
var b=a with{Identity=idB,Revision=2};
var actions=new[]{"click_wire","reset_connections","submit_connections"};
var targetA=new ActionTarget(idA,1,"ProblemComputer","same-slot",actions);
var targetB=targetA with{Identity=idB};
var selected=GameWindowId.From(b);
Check(selected.Find(new[]{a,b})==b,"select B among two windows");
Check(selected.Find(new[]{a}) is null,"no fallback when selected window closes");
Check(selected.Find(new[]{a,b with{Generation=2}}) is null,"no fallback to reused generation");
Check(GameWindows.Target(selected,[targetA,targetB],true)==targetB,"route only selected target");
Check(GameWindows.Target(selected,[targetA,targetB with{Generation=2}],true) is null,"stale target not authorized");
var options=GameWindows.Wires([b,a],[targetB,targetA]);
Check(options.Length==2&&options.All(o=>o.CanStart)&&options[0].Label!=options[1].Label,"both windows listed and distinguishable");
Check(GameWindows.Wires([a,b],[targetA]).Single(o=>o.Id==selected).CanStart==false,"read-only window listed but not runnable");
Check(!GameWindows.Wires([b with{Value=reading with{Screen="menu"}}],[targetB]).Single().CanStart,"menu cannot start wire solver");
var tetrisA=new DatasetRecord<TetrisReading>("games","tetris",1,idA,1,1,null,new(null,null,null,null));
var tetrisB=tetrisA with{Identity=idB};
var arcade=new ActionTarget(idA,1,"ArcadeTetris","same-slot",["move"]);
var ntos=arcade with{Identity=idB,InterfaceName="NtosTetris"};
Check(GameWindows.Tetris([tetrisA,tetrisB],[arcade,ntos]).Count(o=>o.CanStart)==2,"both tetris variants selectable");
Check(GameWindows.Target(GameWindowId.From(tetrisB),[arcade,ntos],false)==ntos,"NTOS target selected");
Check(GameWindows.Target(selected,[ntos],true) is null,"cross-interface target rejected");
Console.WriteLine("Multi-window routing tests passed.");

// Exercise the real SDK's two authenticated GET endpoints without a game client.
using var mock=new GameDiscoveryHandler([a,b],[targetA,targetB]);
using var mockHttp=new HttpClient(mock){BaseAddress=new Uri("http://127.0.0.1:5000")};
var connected=await GameWindows.DiscoverAsync(new InterceptorClient(mockHttp,"read","action"),true,CancellationToken.None);
Check(connected.Choices.Length==2&&connected.Choices.All(o=>o.CanStart),"SDK discovery joins datasets and action targets");
Check(mock.ReadRequests==1&&mock.ActionRequests==1,"read and action requests separated");
var readonlyResult=await GameWindows.DiscoverAsync(new InterceptorClient(mockHttp,"read"),true,CancellationToken.None);
Check(readonlyResult.Choices.Length==2&&readonlyResult.Choices.All(o=>!o.CanStart)&&mock.ActionRequests==1,"no action key still discovers windows");
mock.DenyActions=true;
var deniedResult=await GameWindows.DiscoverAsync(new InterceptorClient(mockHttp,"read","action"),true,CancellationToken.None);
Check(deniedResult.Choices.Length==2&&deniedResult.Choices.All(o=>!o.CanStart),"action authorization failure preserves read-only discovery");
Console.WriteLine("SDK discovery tests passed.");

sealed class GameDiscoveryHandler(DatasetRecord<ProblemComputerReading>[] records,ActionTarget[] targets):HttpMessageHandler
{
    public int ReadRequests{get;private set;}
    public int ActionRequests{get;private set;}
    public bool DenyActions{get;set;}
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        if(request.Method!=HttpMethod.Get)throw new InvalidOperationException("Discovery must not send game actions.");
        var path=request.RequestUri!.AbsolutePath;
        if(path=="/api/v1/actions/targets"&&request.Headers.Authorization?.Parameter=="action")
        {
            ActionRequests++;
            return Task.FromResult(new HttpResponseMessage(DenyActions?HttpStatusCode.Forbidden:HttpStatusCode.OK)
                {Content=JsonContent.Create(targets)});
        }
        if(path=="/api/v1/datasets/games/problem-computer"&&request.Headers.Authorization?.Parameter=="read")
        {
            ReadRequests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=JsonContent.Create(records)});
        }
        throw new InvalidOperationException("Unexpected discovery request: "+path);
    }
}
