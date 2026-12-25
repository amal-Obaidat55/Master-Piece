"""Pack the preview into one file that opens with a double click."""
import base64, pathlib, re
src = pathlib.Path(__file__).parent; root = src.parent.parent.parent / "wwwroot"
b64 = lambda p: base64.b64encode((root / p).read_bytes()).decode()
html = (src / "index.html").read_text("utf-8"); css = (src / "preview.css").read_text("utf-8")
css = re.sub(r"url\(\.\./\.\./wwwroot/(.*?)\)", lambda m: f"url(data:font/woff2;base64,{b64(m[1])})", css)
html = html.replace("../../wwwroot/images/speakup-mark-v2.webp", "data:image/webp;base64," + b64("images/speakup-mark-v2.webp"))
heads, bodies = {}, []
for name in ("kit", "stage", "room", "preview"):
    code = (src / f"{name}.js").read_text("utf-8")
    for line in re.findall(r"^import .*?;$", code, re.M):
        if "'./" not in line: heads[line] = 1
    code = re.sub(r"^import .*?;\n", "", code, flags=re.M)
    exports = re.findall(r"^export (?:const|function) (\w+)", code, re.M)
    code = re.sub(r"^export ", "", code, flags=re.M)
    bodies.append(code if name == "preview" else f"const {{ {', '.join(exports)} }} = (() => {{\n{code}\nreturn {{ {', '.join(exports)} }};\n}})();")
html = html.replace('<link rel="stylesheet" href="preview.css">', f"<style>\n{css}</style>")
html = html.replace('<script type="module" src="preview.js"></script>', '<script type="module">\n' + "\n".join(heads) + "\n" + "\n".join(bodies) + "\n</script>")
(src.parent / "login-ideas.html").write_text(html, "utf-8")
