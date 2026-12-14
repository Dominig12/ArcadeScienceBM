namespace ArcadeScienceBM.Core;

public readonly record struct Cell(int R, int C);
public sealed record Pose(char Kind, Cell[] Cells);
public sealed record Placement(string[] Commands, Board Board, int Lines, double Value);
public sealed class Board
{
    public const int Width = 10, Height = 20;
    public string[] Rows { get; }
    public Board(IEnumerable<string> rows)
    {
        Rows = rows.ToArray();
        if (Rows.Length != Height || Rows.Any(r => r.Length != Width || r.Any(c => !".IOTSZJL".Contains(c))))
            throw new ArgumentException("Invalid board.");
    }
    public static Board Empty() => new(Enumerable.Repeat(new string('.', Width), Height));
    public bool Fits(Pose p) => p.Cells.Length == 4 && p.Cells.Distinct().Count() == 4 &&
        p.Cells.All(c => c.R >= 0 && c.R < Height && c.C >= 0 && c.C < Width && Rows[c.R][c.C] == '.');
    public string[] Overlay(Pose p)
    {
        var a = Rows.Select(r => r.ToCharArray()).ToArray();
        foreach (var c in p.Cells) a[c.R][c.C] = p.Kind;
        return a.Select(r => new string(r)).ToArray();
    }
    public (Board Board, int Lines) Lock(Pose p)
    {
        if (!Fits(p)) throw new InvalidOperationException("Invalid lock.");
        var rows = Overlay(p).Where(r => r.Contains('.')).ToArray();
        int n = Height - rows.Length;
        return (new Board(Enumerable.Repeat(new string('.', Width), n).Concat(rows)), n);
    }
    public Pose? ExtractActive(string[] visible)
    {
        if (visible.Length != Height || visible.Any(r => r.Length != Width)) return null;
        var cells = new List<Cell>(4);
        char kind = '.';
        for (int r = 0; r < Height; r++)
        for (int c = 0; c < Width; c++)
        {
            var v = visible[r][c];
            if (Rows[r][c] != '.')
            {
                if (Rows[r][c] != v) return null;
            }
            else if (v != '.')
            {
                if (!Rules.Kinds.Contains(v) || (kind != '.' && v != kind)) return null;
                kind = v;
                cells.Add(new(r,c));
            }
        }
        if (cells.Count != 4) return null;
        var p = new Pose(kind, cells.ToArray());
        return Rules.IsShape(p) && Fits(p) ? p : null;
    }
}
public static class Rules
{
    public const string Kinds = "IOTSZJL";
    private static readonly Dictionary<char, Cell[]> Shapes = new()
    {
        ['I']=[new(0,0),new(0,1),new(0,2),new(0,3)],
        ['O']=[new(0,0),new(0,1),new(1,0),new(1,1)],
        ['T']=[new(0,0),new(0,1),new(0,2),new(1,1)],
        ['S']=[new(0,1),new(0,2),new(1,0),new(1,1)],
        ['Z']=[new(0,0),new(0,1),new(1,1),new(1,2)],
        ['J']=[new(0,0),new(1,0),new(1,1),new(1,2)],
        ['L']=[new(0,2),new(1,0),new(1,1),new(1,2)]
    };
    public static Pose Spawn(char k, int row=0) => Shift(new(k,Shapes[k]),row,3);
    public static Pose Shift(Pose p,int dr,int dc) => new(p.Kind,p.Cells.Select(c=>new Cell(c.R+dr,c.C+dc)).ToArray());
    // JS Math.round ties toward +infinity, unlike default Math.Round.
    private static int Round(double x)=>(int)Math.Floor(x+0.5);
    public static Pose Rotate(Pose p)
    {
        double r=p.Cells.Average(x=>x.R), c=p.Cells.Average(x=>x.C);
        return new(p.Kind,p.Cells.Select(x=>new Cell(Round(r+x.C-c),Round(c-x.R+r))).ToArray());
    }
    public static string Key(Pose p)=>string.Join(";",p.Cells.OrderBy(x=>x.R).ThenBy(x=>x.C).Select(x=>$"{x.R},{x.C}"));
    private static string Normalized(Pose p)=>Key(Shift(p,-p.Cells.Min(x=>x.R),-p.Cells.Min(x=>x.C)));
    public static bool IsShape(Pose p)
    {
        if (!Shapes.ContainsKey(p.Kind)) return false;
        var q = Spawn(p.Kind);
        for(int i=0;i<4;i++,q=Rotate(q)) if(Normalized(q)==Normalized(p))return true;
        return false;
    }
    public static Pose? Move(Board b,Pose p,string key)
    {
        if(key=="rotate")
        {
            var rotated=Rotate(p);
            foreach(int dc in new[]{0,-1,1,-2,2})
            {
                var q=Shift(rotated,0,dc);
                if(b.Fits(q))return q;
            }
            return null;
        }
        var n=key switch { "left"=>Shift(p,0,-1),"right"=>Shift(p,0,1),"down"=>Shift(p,1,0),_=>throw new ArgumentException("Unknown move.") };
        return b.Fits(n)?n:null;
    }
    public static Pose Drop(Board b,Pose p)
    {
        if(!b.Fits(p))throw new InvalidOperationException("Invalid active piece.");
        while(Move(b,p,"down") is {} next)p=next;
        return p;
    }
    public static int ScoreDelta(int lines,int level)=>20+new[]{0,100,300,500,800}[Math.Clamp(lines,0,4)]*level;
    public static bool SameOrFallen(Pose expected,Pose actual)
    {
        if(expected.Kind!=actual.Kind)return false;
        int dr=actual.Cells.Min(c=>c.R)-expected.Cells.Min(c=>c.R);
        return dr>=0 && Key(Shift(expected,dr,0))==Key(actual);
    }
}
public sealed class Solver
{
    private static readonly string[] Moves=["left","right","rotate"];
    public double Evaluate(Board b,int lines)
    {
        int[] heights=new int[Board.Width];
        int holes=0;
        for(int c=0;c<Board.Width;c++)
        {
            bool covered=false;
            for(int r=0;r<Board.Height;r++)
            {
                if(b.Rows[r][c]!='.')
                {
                    if(!covered)heights[c]=Board.Height-r;
                    covered=true;
                }
                else if(covered)holes++;
            }
        }
        int rough=heights.Zip(heights.Skip(1),(a,z)=>Math.Abs(a-z)).Sum();
        int peak=heights.Max();
        return 0.760666*lines-0.510066*heights.Sum()-0.35663*holes-0.184483*rough
            -0.5*Math.Max(0,peak-12);
    }
    public IReadOnlyList<Placement> Enumerate(Board b,Pose start)
    {
        var results=new List<Placement>();
        if(!b.Fits(start))return results;
        var visited=new HashSet<string>{Rules.Key(start)};
        var landings=new HashSet<string>();
        var queue=new Queue<(Pose Pose,string[] Path)>();
        queue.Enqueue((start,[]));
        while(queue.TryDequeue(out var current))
        {
            var landed=Rules.Drop(b,current.Pose);
            if(landings.Add(Rules.Key(landed)))
            {
                var (board,lines)=b.Lock(landed);
                results.Add(new([..current.Path,"drop"],board,lines,Evaluate(board,lines)));
            }
            foreach(var key in Moves)
            {
                if(Rules.Move(b,current.Pose,key) is {} next && visited.Add(Rules.Key(next)))
                    queue.Enqueue((next,[..current.Path,key]));
            }
        }
        return results;
    }
    public Placement? Plan(Board b,Pose p,char? next=null,int beam=12)
    {
        var options=Enumerate(b,p).OrderByDescending(x=>x.Value).ThenBy(x=>x.Commands.Length).Take(Math.Max(1,beam));
        Placement? best=null;
        double bestValue=double.NegativeInfinity;
        foreach(var option in options)
        {
            double value=option.Value;
            if(next is char kind && Rules.Kinds.Contains(kind))
            {
                var spawn=Rules.Spawn(kind,0);
                if(Rules.Move(option.Board,spawn,"down") is {} fallen && option.Board.Fits(spawn))spawn=fallen;
                var after=Enumerate(option.Board,spawn);
                value+=after.Count==0?-1000:0.65*after.Max(x=>x.Value);
            }
            if(value>bestValue)
            {
                best=option with{Value=value};
                bestValue=value;
            }
        }
        return best;
    }
}
public sealed class LocalGame(int seed=42)
{
    private readonly Random random=new(seed);
    private readonly Solver solver=new();
    private char Pick()=>Rules.Kinds[random.Next(Rules.Kinds.Length)];
    public Board Board {get;private set;}=Board.Empty();
    public Pose? Active {get;private set;}
    public char Next {get;private set;}
    public int Score {get;private set;}
    public int Lines {get;private set;}
    public int Level=>Math.Min(12,Lines/10+1);
    public bool GameOver {get;private set;}
    public int Pieces {get;private set;}
    public void Reset()
    {
        Board=Board.Empty();Score=Lines=Pieces=0;GameOver=false;
        Active=Rules.Spawn(Pick(),1);Next=Pick();
    }
    public bool Step()
    {
        if(GameOver||Active is null)return false;
        var plan=solver.Plan(Board,Active,Next);
        if(plan is null){GameOver=true;return false;}
        Score+=Rules.ScoreDelta(plan.Lines,Level);
        Lines+=plan.Lines;Pieces++;Board=plan.Board;
        var spawn=Rules.Spawn(Next,0);
        Next=Pick();
        if(!Board.Fits(spawn)){Active=null;GameOver=true;return false;}
        Active=Rules.Move(Board,spawn,"down")??spawn;
        return true;
    }
    public string[] Visible()=>Active is {} a&&Board.Fits(a)?Board.Overlay(a):Board.Rows;
}
