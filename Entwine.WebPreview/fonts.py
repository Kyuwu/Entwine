"""Cuts Dalamud's two fonts down to the letters and icons Entwine shows (fonts/*.otf). Needs fonttools: pip install fonttools."""
import os
import re
import subprocess
import sys

here = os.path.dirname(os.path.abspath(__file__))
plugin = os.path.join(here, '..', 'Entwine')
dalamud = os.path.join(os.environ['APPDATA'], 'XIVLauncher', 'dalamudAssets', 'dev', 'UIRes')


def read(path):
    with open(path, encoding='utf-8-sig') as file:
        return file.read()


codes = {m[1]: int(m[2], 16) for m in re.finditer(r'^\s+(\w+) = 0x([0-9A-Fa-f]+),', read(os.path.join(here, '.tools', 'dalamud', 'Dalamud', 'Interface', 'FontAwesome', 'FontAwesomeIcon.cs')), re.M)}
used = set()
for folder, names, files in os.walk(plugin):
    names[:] = [name for name in names if name not in ('bin', 'obj')]
    for name in files:
        if name.endswith('.cs'):
            used |= set(re.findall(r'FontAwesomeIcon\.(\w+)', read(os.path.join(folder, name))))


def cut(source, into, letters):
    subprocess.run([sys.executable, '-m', 'fontTools.subset', os.path.join(dalamud, source), '--unicodes=' + ','.join(f'{letter:X}' for letter in letters),
                    '--output-file=' + os.path.join(here, 'fonts', into), '--layout-features=', '--no-hinting', '--desubroutinize', '--notdef-outline', '--name-IDs=*'], check=True)


cut('NotoSansCJKjp-Medium.otf', 'text.otf', [*range(0x20, 0x100), *range(0x2010, 0x2028), *range(0x2190, 0x2194)])
cut('FontAwesomeFreeSolid.otf', 'icons.otf', sorted(codes[name] for name in used if codes.get(name)))
print(f'{len(used)} icons')
