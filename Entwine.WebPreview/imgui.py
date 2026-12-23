"""Writes the glue between Dalamud's ImGui bindings and ImGui itself, for the browser.

On Windows the bindings look their functions up by name in cimgui.dll. A browser has no such file: ImGui is built into the
program, so this makes the list of its functions (native/table.cpp), and one example of every shape of call the bindings make
(ImGui/Shapes.g.cs), which the .NET build needs to see to make the calls possible. Run by setup.ps1, after it fetched the sources.
"""
import os
import re

here = os.path.dirname(os.path.abspath(__file__))
tools = os.path.join(here, '.tools')


def read(path):
    with open(path, encoding='utf-8-sig', errors='replace') as file:
        return file.read()


names = {int(m[1]): m[2] for m in re.finditer(r'funcTable\.Load\((\d+), "([^"]+)"\)', read(os.path.join(tools, 'bindings', 'Generated', 'FunctionTable.cs')))}
header = read(os.path.join(tools, 'cimgui.h'))
there = set(re.findall(r'\b(\w+)\s*\(', header)) | {'igCustom_SetAssertCallback', 'igCustom_GetInputTextState'}

rows = []
for index in range(max(names) + 1):
    name = names.get(index)
    rows.append(f'    {{"{name}", (void*)&{name}}},' if name in there else f'    {{"{name}", nullptr}},')
with open(os.path.join(tools, 'table.cpp'), 'w', encoding='utf-8', newline='\n') as file:
    file.write('''// Made by imgui.py: every function the bindings ask for, by name.
#include "imgui/imgui.h"
#include "imgui/imgui_internal.h"
#include "cimgui.h"
#include <cstring>

ImGuiAssertCallback g_AssertCallback = nullptr;
extern "C" void igCustom_SetAssertCallback(ImGuiAssertCallback callback) { g_AssertCallback = callback; }
extern "C" void* igCustom_GetInputTextState() { return &GImGui->InputTextState; }

static const struct { const char* name; void* function; } functions[] = {
''' + '\n'.join(rows) + '''
};

extern "C" void* entwine_imgui(int index) { return index >= 0 && index < (int)IM_ARRAYSIZE(functions) ? functions[index].function : nullptr; }
extern "C" int entwine_imgui_named(int index, const char* name) { return index >= 0 && index < (int)IM_ARRAYSIZE(functions) && !strcmp(functions[index].name, name); }
''')



# The one function the bindings import by hand takes a function too (see plain, below): it is imported with a pointer there instead.
by_hand = os.path.join(tools, 'bindings', 'Custom', 'ImGuiNative.Custom.cs')
text = read(by_hand)
if 'InputTextPlain' not in text:
    declared = re.search(r'public static partial byte InputTextEx\((.*?)\);', text, re.S)
    typed = 'delegate* unmanaged[Cdecl]<ImGuiInputTextCallbackData*, int> callback'
    assert typed in declared[1]
    plainly = re.sub(r' = [\w.]+', '', declared[1]).replace(typed, 'void* callback')
    text = text.replace(declared[0], f'private static partial byte InputTextPlain({plainly});\n\n    public static byte InputTextEx({declared[1]})\n'
                                     '        => InputTextPlain(label, hint, buf, bufSize, sizeArg, flags, callback, userData);')
    with open(by_hand, 'w', encoding='utf-8', newline='\n') as file:
        file.write(text)


def pieces(text):
    """The types in a list of them, split at the commas that are not inside another list."""
    depth, start, parts = 0, 0, []
    for at, letter in enumerate(text):
        depth += {'<': 1, '>': -1}.get(letter, 0)
        if letter == ',' and depth == 0:
            parts.append(text[start:at])
            start = at + 1
    return [part.strip() for part in parts + [text[start:]]]


def plain(text):
    """The browser's runtime cannot hand a function over in these calls, only a pointer: so it is made one, which it is."""
    out, at = [], 0
    for m in begin.finditer(text):
        if m.start() < at:
            continue
        depth, end = 1, m.end()
        while depth:
            depth += {'<': 1, '>': -1}.get(text[end], 0)
            end += 1
        types = pieces(text[m.end():end - 1])
        call = re.match(r'\s*\)\s*\(?(?:ImGuiP?\.)?funcTable\[\d+\]\)\(', text[end:])
        if not call or not any(part.startswith('delegate') for part in types):
            continue
        first = last = end + call.end()
        depth = 1
        while depth:
            depth += {'(': 1, ')': -1}.get(text[last], 0)
            last += 1
        given = pieces(text[first:last - 1])
        given = [f'(void*){value}' if kind.startswith('delegate') else value for kind, value in zip(types, given)]
        types = ['void*' if part.startswith('delegate') else part for part in types]
        out.append(text[at:m.end()] + ', '.join(types) + '>' + text[end:first] + ', '.join(given) + ')')
        at = last
    return ''.join(out) + text[at:], len(out)


shapes = {}
begin = re.compile(r'\(\(delegate\*\s*unmanaged\[[^\]]*\]\s*<')
for folder, _, files in os.walk(os.path.join(tools, 'bindings')):
    for name in files:
        if not name.endswith('.cs'):
            continue
        path = os.path.join(folder, name)
        before = read(path)
        text, _ = plain(before)

        # Each of these calls stays a piece of its own: folded into the plugin's code, compiled ahead of time, they are not found again.
        if 'funcTable[' in text:
            text = text.replace('MethodImplOptions.AggressiveInlining', 'MethodImplOptions.NoInlining')
        if text != before:
            with open(path, 'w', encoding='utf-8', newline='\n') as file:
                file.write(text)
        for m in begin.finditer(text):
            depth, end = 1, m.end()
            while depth:
                depth += {'<': 1, '>': -1}.get(text[end], 0)
                end += 1
            index = re.match(r'\s*\)\s*\(?(?:ImGuiP?\.)?funcTable\[(\d+)\]', text[end:])
            if index:
                types = tuple(pieces(re.sub(r'\s+', ' ', text[m.end():end - 1])))
                shapes.setdefault(types, int(index[1]))

lines = []
for count, (types, index) in enumerate(sorted(shapes.items(), key=lambda s: s[1])):
    *takes, gives = types
    args = ', '.join(f'{part} a{i}' for i, part in enumerate(takes))
    lines.append(f'    [DllImport("cimgui", EntryPoint = "{names[index]}")] internal static extern {gives} S{count}({args});')
with open(os.path.join(here, 'ImGui', 'Shapes.g.cs'), 'w', encoding='utf-8', newline='\n') as file:
    file.write('''// Made by imgui.py: one real function for every shape of call the bindings make. Never called: the build reads them.
#nullable disable
#pragma warning disable
using System.Numerics;
using System.Runtime.InteropServices;
using HexaGen.Runtime;

namespace Dalamud.Bindings.ImGui;

internal static unsafe class Shapes
{
''' + '\n'.join(lines) + '\n}\n')

print(f'{len(names)} functions, {sum(n not in there for n in names.values())} of them not in this ImGui: {[n for n in names.values() if n not in there][:12]}; {len(lines)} shapes of call')
