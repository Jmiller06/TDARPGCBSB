// Draws the sky around the starting island as a picture (0.3.3): dotnet run -- <seed> <half-width in units> <pixels> <out.ppm>.
// Green: Sky Meadows, grey: Rocky, darker: islets, yellow: the starting island, red: the Rocky island near it (0.4.4).
using Driftlanders.Core.World;
int seed = int.Parse(args[0]); float half = float.Parse(args[1]); int px = int.Parse(args[2]);
var w = new IslandWorld(seed);
float cx = w.StartIsland.CenterX, cy = w.StartIsland.CenterY;
using var f = System.IO.File.Create(args[3]);
var hdr = System.Text.Encoding.ASCII.GetBytes($"P6\n{px} {px}\n255\n"); f.Write(hdr);
var row = new byte[px * 3];
for (int j = 0; j < px; j++) {
  for (int i = 0; i < px; i++) {
    float u = cx - half + 2 * half * i / px, v = cy - half + 2 * half * j / px;
    var isl = w.IslandAt(u, v);
    byte r=40,g=60,b=110;
    if (isl is { } k) {
      if (k.Biome == Biome.Rocky) { r=170;g=170;b=175; } else { r=90;g=160;b=80; }
      if (k.Radius < 6.5f) { r=(byte)(r*0.75); g=(byte)(g*0.75); b=(byte)(b*0.75);} 
      if (k == w.NearRocky) { r=225;g=130;b=120; }
      if (k == w.NearWoodlands) { r=40;g=110;b=50; }
      if (k == w.StartIsland) { r=230;g=210;b=90; }
    }
    row[i*3]=r; row[i*3+1]=g; row[i*3+2]=b;
  }
  f.Write(row);
}
