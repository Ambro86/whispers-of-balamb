"""Build Windows or finalize the authored Amethyst archive. No game executable is bundled."""
import hashlib
import json
from pathlib import Path
import sys
from zipfile import ZipFile, ZIP_DEFLATED

base = Path(sys.argv[1]).resolve()
files = base / 'staging' / 'files'
out = base / 'archives'
out.mkdir(exist_ok=True)
tools = Path(__file__).resolve().parent
inventory = json.loads((files / 'Build' / 'Inventory.json').read_text(encoding='utf-8-sig'))
id_ = 'final-fantasy-viii-remastered'
profile = 'Reloaded-II/Apps/ffviii.exe/AppConfig.json'
launcher = 'FFVIII_LAUNCHER.exe'
patched = 'a72bd44ea198dfe45460dbd3d58298cc2d874a7950e34e0b01211b7976613051'
prefix = 'WhispersOfBalamb-v0.1.225-beta-'
items = {p.relative_to(files).as_posix():p for p in files.rglob('*') if p.is_file()}
for k, v in inventory.items():
    assert hashlib.sha256(items[k.replace('\\','/')].read_bytes()).hexdigest()==v.lower(), k
assert set(items)=={k.replace('\\','/') for k in inventory} | {
    'Prepare.ps1', 'Build/Inventory.json', 'Build/Launcher.local', 'Build/Profile.local'}
assert all(not f.lower().endswith(('.exe','.dat','.zzz','.sav','.onnx','.wav','.mp4','.pdb','.log')) for f in items)
for stub in ['Launcher.local','Profile.local']:
    assert (files / 'Build' / stub).read_text()=='Generated locally by Whispers of Balamb setup.'

if sys.argv[2] == 'amm':
    with ZipFile(base/'author.zip') as orig:
        spec=json.loads(orig.read('manifest.json').decode('utf-8-sig'))
        assert spec['gameId']==id_ and spec['modVersion']=='0.1.225' and spec['pluginId']=='buu420'
        assert spec['preInstall']['failureFatal'] and spec['preInstall']['runOnUpdate']
        assert spec['preInstall']['executable']=='files/Prepare.ps1'
        assert set(orig.namelist())=={'manifest.json'}|{'files/'+x for x in items}
        for key,path in items.items():
            assert orig.read('files/'+key)==path.read_bytes()
    # Explicit file actions keep setup tools out of the game directory. The two
    # .local templates get populated under staging, after the user consents.
    runtime={k.replace('\\','/'):v.lower() for k,v in inventory.items() if not k.startswith('Build\\')}
    mappings={k:k for k in runtime if k!='dinput8.dll'}
    mappings.update({'Build/Profile.local':profile, 'Build/Launcher.local':launcher,'dinput8.dll':'dinput8.dll'})
    spec['installActions']=[dict(type='copyFile',source=k,target=v) for k,v in mappings.items()]
    spec['verify']=[dict(type='hashEquals',path=k,sha256=v) for k,v in {**runtime,launcher:patched}.items()]
    spec['verify'].append(dict(type='fileExists',path=profile))
    dst = out/(prefix+'amm.zip')
    with ZipFile(dst,'w',ZIP_DEFLATED,compresslevel=6) as z:
        z.writestr('manifest.json',json.dumps(spec,indent=2))
        for key,path in items.items(): z.write(path,'files/'+key)
elif sys.argv[2]=='windows':
    dst=out/(prefix+'windows.zip')
    with ZipFile(dst,'w',ZIP_DEFLATED,compresslevel=6) as z:
        for key,path in items.items(): z.write(path,'files/'+key)
        for name in ('Install.cmd','Restore.cmd','Setup.ps1'): z.write(tools/name,name)
        z.write(files/'WhispersOfBalamb'/'README.md','Start Here.txt')
else: raise ValueError('choose amm or windows')
with ZipFile(dst) as z:
    assert not z.testzip()
    assert len(z.namelist())==len(set(n.lower() for n in z.namelist()))
print(dst.name, hashlib.sha256(dst.read_bytes()).hexdigest())
