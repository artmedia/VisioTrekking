using System.Globalization;
using System.Xml.Linq;

namespace VisioTrekking;

public sealed record GpxPoint(double Lat, double Lon, double Ele);

/// <summary>Tracciato GPX: punti (trkpt, oppure rtept) e distanze cumulate in metri.</summary>
public sealed class GpxTrack
{
    public const double MPerDegLat = 110574, MPerDegLon = 111320;
    public string Name { get; private init; } = "Percorso";
    public List<GpxPoint> Points { get; private init; } = new();
    public double[] Cum { get; private set; } = Array.Empty<double>();
    public double Length => Cum.Length > 0 ? Cum[^1] : 0;

    public static GpxTrack Load(Stream s)
    {
        var doc = XDocument.Load(s);
        var els = doc.Descendants().Where(e => e.Name.LocalName == "trkpt").ToList();
        if (els.Count == 0) els = doc.Descendants().Where(e => e.Name.LocalName == "rtept").ToList();
        if (els.Count < 2) throw new InvalidDataException("Il GPX non contiene un tracciato (trkpt/rtept).");
        static double D(string? v) => double.Parse(v ?? "0", CultureInfo.InvariantCulture);

        var t = new GpxTrack
        {
            Name = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "name")?.Value.Trim() ?? "Percorso",
            Points = els.Select(e => new GpxPoint(D(e.Attribute("lat")?.Value), D(e.Attribute("lon")?.Value),
                D(e.Elements().FirstOrDefault(x => x.Name.LocalName == "ele")?.Value))).ToList()
        };
        t.Cum = new double[t.Points.Count];
        for (int i = 1; i < t.Points.Count; i++)
        {
            var a = t.Points[i - 1]; var b = t.Points[i];
            double dx = (b.Lon - a.Lon) * MPerDegLon * Math.Cos(a.Lat * Math.PI / 180);
            double dy = (b.Lat - a.Lat) * MPerDegLat;
            t.Cum[i] = t.Cum[i - 1] + Math.Sqrt(dx * dx + dy * dy);
        }
        return t;
    }
}
