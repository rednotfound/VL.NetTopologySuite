# Assets of the help patches

`countries.wkt`, `countries.txt`, `cities.wkt` and `cities.txt` are made from
[Natural Earth](https://www.naturalearthdata.com/) (public domain): the 1:110m countries and the
1:10m populated places. `tools\Make-WorldHelpData.py` writes them; each `.txt` holds one name per
line, in the order of the geometries in the `.wkt` beside it.
