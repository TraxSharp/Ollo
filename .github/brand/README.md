# The Ollo mark

A recording becoming a note: three sound bars, then two lines of text. The wordmark is JetBrains Mono Bold, converted
to outlines. `#2347c8` on a light ground, `#8fa8ff` on a dark one (`-on-dark` files).

`draw.py` writes every SVG here; edit it, never the output. From the repository root, in a container:

```bash
docker run --rm -v "$PWD/.github/brand:/b" python:3.12-slim sh -c "pip -q install fonttools==4.54.1 && \
  python3 -c \"import urllib.request,zipfile,io; z=zipfile.ZipFile(io.BytesIO(urllib.request.urlopen('https://github.com/JetBrains/JetBrainsMono/releases/download/v2.304/JetBrainsMono-2.304.zip').read())); open('/tmp/f.ttf','wb').write(z.read('fonts/ttf/JetBrainsMono-Bold.ttf'))\" && \
  python3 -I /b/draw.py /b /tmp/f.ttf"
```
