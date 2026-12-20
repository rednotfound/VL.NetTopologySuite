"""Natural Earth (public domain) -> the WKT and name files of the help patch
'Example Ask a world map what is under the mouse'.
Run with: python -I Make-WorldHelpData.py <out folder> [<cities.geojson> <countries.geojson>]
The two inputs default to the sibling repositories vl-geojson and vl-overworld, beside this one."""
import json, sys, os

_parent = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
CITIES = sys.argv[2] if len(sys.argv) > 2 else os.path.join(
    _parent, "vl-geojson", "help", "VL.NetTopologySuite.GeoJSON", "Assets", "ne_10m_populated_places_simple.geojson")
COUNTRIES = sys.argv[3] if len(sys.argv) > 3 else os.path.join(
    _parent, "vl-overworld", "help", "Assets", "countries-population.geojson")
out = sys.argv[1]
os.makedirs(out, exist_ok=True)

def num(v, d):
    s = f"{round(v, d):.{d}f}".rstrip("0").rstrip(".")
    return "0" if s in ("-0", "") else s

def ring(r, d):
    pts = [(num(x, d), num(y, d)) for x, y, *_ in r]
    dedup = [pts[0]]
    for p in pts[1:]:
        if p != dedup[-1]:
            dedup.append(p)
    if dedup[0] != dedup[-1]:
        dedup.append(dedup[0])
    return "(" + ", ".join(f"{x} {y}" for x, y in dedup) + ")"

def polygon(rings, d):
    return "(" + ", ".join(ring(r, d) for r in rings) + ")"

def lasting(rings, d):
    # A tiny island can collapse to a line once rounded: drop rings left with fewer than 4 points.
    return [r for r in rings if len({(num(x, d), num(y, d)) for x, y, *_ in r}) >= 3]

def write(name, text):
    with open(os.path.join(out, name), "w", encoding="utf-8", newline="\r\n") as f:
        f.write(text)

cities = json.load(open(CITIES, encoding="utf-8"))["features"]
cities.sort(key=lambda f: -(f["properties"].get("pop_max") or 0))
pts, names = [], []
for f in cities:
    x, y = f["geometry"]["coordinates"][:2]
    p = f["properties"]
    pts.append(f"({num(x, 3)} {num(y, 3)})")
    names.append(f'{p["name"]}, {p["adm0name"]}'.replace("\n", " "))
write("cities.wkt", "MULTIPOINT (" + ", ".join(pts) + ")\n")
write("cities.txt", "\n".join(names))

countries = json.load(open(COUNTRIES, encoding="utf-8"))["features"]
countries.sort(key=lambda f: f["properties"]["name"])
parts, cnames = [], []
for f in countries:
    g = f["geometry"]
    if g["type"] == "Polygon":
        parts.append("POLYGON " + polygon(g["coordinates"], 3))
    elif g["type"] == "MultiPolygon":
        polys = [lasting(p, 3) for p in g["coordinates"]]
        polys = [p for p in polys if p]
        parts.append("MULTIPOLYGON (" + ", ".join(polygon(p, 3) for p in polys) + ")")
    else:
        raise SystemExit("unexpected " + g["type"])
    cnames.append(f["properties"]["name"])
write("countries.wkt", "GEOMETRYCOLLECTION (" + ", ".join(parts) + ")\n")
write("countries.txt", "\n".join(cnames))

print(len(pts), "cities,", len(parts), "countries")
for n in os.listdir(out):
    print(f"{os.path.getsize(os.path.join(out, n)):>9}  {n}")
