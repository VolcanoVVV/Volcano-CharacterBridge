"""Build a disposable example of extending the 0.9.0 Gen2 editor. Never edits the input SDK."""
import argparse
from hashlib import sha256
from pathlib import Path
import shutil
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / 'tools'))
from new_author_copy import make_copy


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError(f'Unsupported editor version. Review manually near {old[:70]!r}')
    return text.replace(old, new)


def prepare(source, destination):
    make_copy(source, destination)
    sdk = destination / 'SDK'
    unity = sdk / 'Unity'
    editor = unity / 'Assets/Editor'
    files = ('CBStyleProfile', 'CBGameShader', 'CBShaderIsolation', 'CBIsolationTests', 'CBGameShaderTests')
    paths = {name: editor / (name + '.cs') for name in files}
    code = {name: path.read_text(encoding='utf-8-sig') for name, path in paths.items()}
    if any('PaperDemo' in text for text in code.values()):
        raise ValueError('Use a clean SDK without PaperDemo')

    # A regular, non-emissive material using existing fields. Do not repurpose a game's key.
    key = 'CBStyleProfile'
    pos = code[key].index('new Look("混合光照/异环"')
    end = code[key].index('\n };', pos)
    example = '''
  new Look("示例/纸绘", new Vector4(.12f,.035f,.28f,.34f), new Vector4(.2f,28,.065f,.70f),
   new Vector4(1,1,1,.96f), new Color(.77f,.81f,.92f,.38f),.65f){sceneLight=true},'''
    code[key] = code[key][:end] + example + code[key][end:]

    key = 'CBGameShader'
    case = 'case "混合光照/异环":return "Neverness";'
    code[key] = once(code[key], case, case + '\n   case "示例/纸绘":return "PaperDemo";')
    if 'AdditionalModule(' in code[key]:
        count = 9
        before = 'AdditionalModule(string key)=>key=="Gouache";'
        code[key] = once(code[key], before, before[:-1] + '||key=="PaperDemo";')
    else:
        count = 8
        # The 7-style SDK only has the locked dispatch table. Add one explicitly
        # named editor-only option, retaining the original rejection for all other keys.
        key = 'CBShaderIsolation'
        before = 'if(!src.Substring(start,end-start).Contains(include))throw new InvalidDataException("Missing game "+key);'
        code[key] = once(code[key], before, '''if(key=="PaperDemo"){
    if(src.Substring(start,end-start).Contains(include)||
       !File.Exists("ShaderSources/Games/"+key+"/"+Gen+key+".cginc"))
     throw new InvalidDataException("Missing or duplicate PaperDemo");
   }else ''' + before)

    key = 'CBIsolationTests'
    tail = '"Gouache"};' if count == 9 else '"Neverness"};'
    code[key] = once(code[key], tail, tail[:-2] + ',"PaperDemo"};')
    key = 'CBGameShaderTests'
    code[key] = once(code[key], f'games.Count=={count-1}&&pairs=={2*(count-1)}',
                     f'games.Count=={count}&&pairs=={2*count}')

    target = unity / 'ShaderSources/Games/PaperDemo/CBStyles/Gen2/PaperDemo.cginc'
    target.parent.mkdir(parents=True, exist_ok=False)
    shutil.copyfile(HERE / target.name, target)
    for name, path in paths.items():
        if path.read_text(encoding='utf-8-sig') != code[name]:
            path.write_text(code[name], encoding='utf-8', newline='\n')
    # Keep the base manifest untouched. This copy is deliberately not a release SDK.
    with (destination / 'PaperDemo.sha256').open('x', encoding='utf-8', newline='\n') as output:
        for path in [*paths.values(), target]:
            output.write(f'{sha256(path.read_bytes()).hexdigest()}  {path.relative_to(sdk).as_posix()}\n')
    print(f'PAPER LAB {count} styles, expected {count ** 2} dependency mutations')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('destination', type=Path)
    parser.add_argument('--source', type=Path, default=HERE.parents[1] / 'SDK')
    args = parser.parse_args()
    prepare(args.source, args.destination)
