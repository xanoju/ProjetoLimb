# Gera a biblioteca de efeitos em Game/Shaders/Library/ (um .gdshader por efeito).
# Uso:  python Tools/ShaderLibrary/gerar_biblioteca.py
# Os arquivos gerados são sobrescritos; edite este gerador (e families_*.py), não os .gdshader.
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import families_a, families_b, families_c

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Game", "Shaders", "Library")

def main():
    effects = []
    for module in (families_a, families_b, families_c):
        for family in module.FAMILIES:
            effects.extend(family())
    slugs = [e['slug'] for e in effects]
    dup = {s for s in slugs if slugs.count(s) > 1}
    if dup:
        raise SystemExit(f"slugs repetidos: {sorted(dup)}")
    os.makedirs(OUT, exist_ok=True)
    for old in os.listdir(OUT):
        if old.endswith(".gdshader"):
            os.remove(os.path.join(OUT, old))
    for i, e in enumerate(effects, 1):
        with open(os.path.join(OUT, f"{i:03d}_{e['slug']}.gdshader"), "w", encoding="utf-8", newline="\n") as f:
            f.write(e['code'])
    print(f"{len(effects)} efeitos gerados em {OUT}")

if __name__ == "__main__":
    main()
