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
