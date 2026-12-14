namespace ArcadeScienceBM.Core;

public sealed record WirePair(int Id,string Color);
public sealed record WireClick(string Side,string Color);
public static class WireSolver
{
    private static readonly HashSet<string> Colors=new(["red","blue","green","yellow","purple","orange","cyan"],StringComparer.Ordinal);
    public static WireClick[] Plan(IEnumerable<WirePair> pairs)
    {
        var all=pairs.ToArray();
        if(all.Length is <1 or >7||all.Select(p=>p.Id).Distinct().Count()!=all.Length||
            all.Select(p=>p.Color).Distinct(StringComparer.Ordinal).Count()!=all.Length||
            all.Any(p=>!Colors.Contains(p.Color)))
            throw new InvalidOperationException("Неоднозначные или неизвестные контакты.");
        return all.SelectMany(p=>new[]{new WireClick("left",p.Color),new WireClick("right",p.Color)}).ToArray();
    }
}
