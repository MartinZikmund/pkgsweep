"""Fills a folder with made-up caches for trying out the app: demo-caches.py <folder> [extra packages]
Files are sparse, so they take up almost no disk space."""
import base64, hashlib, json, os, random, sys, time
root = sys.argv[1]; random.seed(7)
now = time.time(); DAY = 86400
times = {}
def sparse(path, size, used):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    if sys.platform == "win32":
        sparse_on_windows(path, size)
    else:
        with open(path, "wb") as f: f.truncate(size)
    times[path] = used
def sparse_on_windows(path, size):
    import ctypes
    from ctypes import wintypes
    k = ctypes.WinDLL("kernel32", use_last_error=True); k.CreateFileW.restype = wintypes.HANDLE
    h = wintypes.HANDLE(k.CreateFileW(path, 0xC0000000, 0, None, 2, 0x80, None)); n = wintypes.DWORD()
    assert k.DeviceIoControl(h, 0x900C4, None, 0, None, 0, ctypes.byref(n), None)
    k.SetFilePointerEx(h, ctypes.c_longlong(size), None, 0); k.SetEndOfFile(h); k.CloseHandle(h)
def text(path, content, used):
    os.makedirs(os.path.dirname(path), exist_ok=True); open(path, "w", newline="").write(content); times[path] = used
MB = 1 << 20
def package(id, version, mb, days):
    d = os.path.join(root, "home", ".nuget", "packages", id, version); used = now - days * DAY
    text(os.path.join(d, ".nupkg.metadata"), json.dumps({"version": 2, "contentHash": "x", "source": "https://api.nuget.org/v3/index.json"}), used)
    text(os.path.join(d, id + ".nuspec"), "<package/>", used)
    sparse(os.path.join(d, f"{id}.{version}.nupkg"), int(mb * MB * .4), used)
    sparse(os.path.join(d, "lib", "net10.0", id + ".dll"), int(mb * MB * .6), used)
P = {"microsoft.windowsappsdk": 310, "skiasharp.nativeassets.win32": 84, "microsoft.netcore.app.ref": 38, "uno.winui": 190, "avalonia": 46, "microsoft.codeanalysis.csharp": 62,
     "newtonsoft.json": 7, "serilog": 5, "serilog.sinks.console": 2, "automapper": 3, "dapper": 2, "polly": 4, "fluentvalidation": 3, "moq": 5, "xunit.core": 3, "nunit": 9, "mediatr": 1,
     "microsoft.entityframeworkcore": 14, "microsoft.data.sqlclient": 48, "npgsql": 8, "grpc.tools": 72, "google.protobuf": 11, "azure.core": 9, "azure.storage.blobs": 13, "humanizer.core": 4,
     "bogus": 6, "spectre.console": 5, "benchmarkdotnet": 7, "system.text.json": 6, "microsoft.playwright": 180}
used = []
for id, mb in P.items():
    count = random.randint(3, 8); major = random.randint(2, 12)
    for i in range(count):
        v = f"{major}.{i}.{random.randint(0, 4)}"; package(id, v, mb * random.uniform(.85, 1.1), 40 + (count - i) * 25 if i < count - 1 else 12)
        if id not in ("bogus", "nunit", "mediatr", "grpc.tools", "microsoft.playwright") and i == count - 1: used.append(f"{id}/{v}")
EXTRA = int(sys.argv[2]) if len(sys.argv) > 2 else 0
for i in range(EXTRA): package(f"contoso.library{i // 10}", f"1.{i % 10}.0", 3, 60 + i % 90)
for i in range(260): sparse(os.path.join(root, "data", "NuGet", "v3-cache", "a1b2$api.nuget.org_v3_index.json", f"nupkg_{i}.dat"), random.randint(1, 26) * MB, now - 60 * DAY)
sparse(os.path.join(root, "data", "NuGet", "v3-cache", "a1b2$api.nuget.org_v3_index.json", "nupkg_new.dat"), 90 * MB, now - DAY)
c = os.path.join(root, "npm", "_cacache")
for i in range(420):
    age = 90 if i % 5 else 2; key = f"make-fetch-happen:request-cache:https://registry.npmjs.org/pkg{i}/-/pkg{i}-1.0.0.tgz"
    h = hashlib.sha512(key.encode()); hx = h.hexdigest()
    size = random.randint(1, 14) * MB
    sparse(os.path.join(c, "content-v2", "sha512", hx[:2], hx[2:4], hx[4:]), size, now - age * DAY)
    e = json.dumps({"key": key, "integrity": "sha512-" + base64.b64encode(h.digest()).decode(), "time": int((now - age * DAY) * 1000), "size": size}, separators=(",", ":"))
    ix = hashlib.sha256(key.encode()).hexdigest()
    text(os.path.join(c, "index-v5", ix[:2], ix[2:4], ix[4:]), "\n" + hashlib.sha1(e.encode()).hexdigest() + "\t" + e, now - age * DAY)
for name, mb, days in (("create-vite", 38, 70), ("cowsay", 1, 120), ("prettier", 22, 45)):
    d = os.path.join(root, "npm", "_npx", hashlib.sha1(name.encode()).hexdigest()[:16])
    text(os.path.join(d, "package.json"), json.dumps({"dependencies": {name: "^1.0.0"}, "_npx": {"packages": [name]}}), now - days * DAY)
    sparse(os.path.join(d, "node_modules", name, "index.js"), mb * MB, now - days * DAY)
for f, mb in (((".gradle", "caches", "modules-2", "a.jar"), 2900), ((".cargo", "registry", "cache", "b.crate"), 760), ((".m2", "repository", "c.jar"), 410)): sparse(os.path.join(root, "home", *f), mb * MB, now)
def project(name, days, packages):
    d = os.path.join(root, "code", name); p = os.path.join(d, name + ".csproj"); t = now - days * DAY
    text(p, "<Project />", t)
    files = [f"/cache/{x.split('/')[0]}/{x.split('/')[1]}/{x.replace('/', '.')}.nupkg.sha512" for x in packages]
    text(os.path.join(d, "obj", "project.nuget.cache"), json.dumps({"version": 2, "dgSpecHash": "a", "success": True, "projectFilePath": p, "expectedPackageFiles": files, "logs": []}, indent=2), t)
project("Shop.Web", 2, used[:14]); project("Shop.Api", 5, used[10:]); project("Weather", 11, used[:6]); project("OldDemo", 200, used[3:9])
# The virus scanner and the indexer open new files, so set the times until they stay.
for _ in range(10):
    changed = [p for p, t in times.items() if abs(os.stat(p).st_atime - t) > 5]
    if not changed: break
    for p in changed: os.utime(p, (times[p], times[p]))
    time.sleep(3)
print("ok", len(used), "used packages")
