#!/usr/bin/env python3
"""Fills a folder with made-up caches, for trying the app: demo-caches.py <folder>

Start the app with "--root <folder>" to use them. The files look large but are sparse, so they take up almost no space.
"""
import base64
import hashlib
import json
import os
import random
import sys
import time

MB = 1 << 20
DAY = 24 * 60 * 60
NOW = time.time()
ROOT = os.path.abspath(sys.argv[1])

# The size of one version in MB
PACKAGES = {
    "microsoft.windowsappsdk": 310, "skiasharp.nativeassets.win32": 84, "microsoft.netcore.app.ref": 38, "uno.winui": 190,
    "avalonia": 46, "microsoft.codeanalysis.csharp": 62, "newtonsoft.json": 7, "serilog": 5, "serilog.sinks.console": 2,
    "automapper": 3, "dapper": 2, "polly": 4, "fluentvalidation": 3, "moq": 5, "xunit.core": 3, "nunit": 9, "mediatr": 1,
    "microsoft.entityframeworkcore": 14, "microsoft.data.sqlclient": 48, "npgsql": 8, "grpc.tools": 72, "google.protobuf": 11,
    "azure.core": 9, "azure.storage.blobs": 13, "humanizer.core": 4, "bogus": 6, "spectre.console": 5, "benchmarkdotnet": 7,
    "system.text.json": 6, "microsoft.playwright": 180,
}
NOT_IN_PROJECTS = {"bogus", "nunit", "mediatr", "grpc.tools", "microsoft.playwright"}

last_used = {}


def write_text(path, content, used):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="") as file:
        file.write(content)
    last_used[path] = used


def write_sparse(path, size, used):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as file:
        if sys.platform == "win32":
            set_sparse_size_on_windows(file, size)
        else:
            file.truncate(size)
    last_used[path] = used


def set_sparse_size_on_windows(file, size):
    # truncate() would write zeros
    import ctypes
    import msvcrt
    from ctypes import wintypes

    set_sparse = 0x900C4
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    handle = wintypes.HANDLE(msvcrt.get_osfhandle(file.fileno()))
    returned = wintypes.DWORD()
    if not (
        kernel.DeviceIoControl(handle, set_sparse, None, 0, None, 0, ctypes.byref(returned), None)
        and kernel.SetFilePointerEx(handle, ctypes.c_longlong(size), None, 0)
        and kernel.SetEndOfFile(handle)
    ):
        raise ctypes.WinError(ctypes.get_last_error())


def add_nuget_package(id, version, megabytes, days):
    folder = os.path.join(ROOT, "home", ".nuget", "packages", id, version)
    used = NOW - days * DAY
    metadata = {"version": 2, "contentHash": "x", "source": "https://api.nuget.org/v3/index.json"}
    write_text(os.path.join(folder, ".nupkg.metadata"), json.dumps(metadata), used)
    write_text(os.path.join(folder, f"{id}.nuspec"), "<package/>", used)
    write_sparse(os.path.join(folder, f"{id}.{version}.nupkg"), int(megabytes * MB * 0.4), used)
    write_sparse(os.path.join(folder, "lib", "net10.0", f"{id}.dll"), int(megabytes * MB * 0.6), used)


def add_nuget_packages():
    """Returns the versions that projects can use."""
    usable = []
    for id, megabytes in PACKAGES.items():
        count = random.randint(3, 8)
        major = random.randint(2, 12)
        for i in range(count):
            is_latest = i == count - 1
            version = f"{major}.{i}.{random.randint(0, 4)}"
            add_nuget_package(id, version, megabytes * random.uniform(0.85, 1.1), 12 if is_latest else 40 + (count - i) * 25)
            if is_latest and id not in NOT_IN_PROJECTS:
                usable.append((id, version))
    return usable


def add_nuget_downloads():
    folder = os.path.join(ROOT, "data", "NuGet", "v3-cache", "a1b2$api.nuget.org_v3_index.json")
    for i in range(260):
        write_sparse(os.path.join(folder, f"nupkg_{i}.dat"), random.randint(1, 26) * MB, NOW - 60 * DAY)
    write_sparse(os.path.join(folder, "nupkg_new.dat"), 90 * MB, NOW - DAY)


def add_npm_downloads():
    cache = os.path.join(ROOT, "npm", "_cacache")
    for i in range(420):
        used = NOW - (90 if i % 5 else 2) * DAY
        size = random.randint(1, 14) * MB
        key = f"make-fetch-happen:request-cache:https://registry.npmjs.org/pkg{i}/-/pkg{i}-1.0.0.tgz"
        content = hashlib.sha512(key.encode())
        name = content.hexdigest()
        write_sparse(os.path.join(cache, "content-v2", "sha512", name[:2], name[2:4], name[4:]), size, used)

        integrity = "sha512-" + base64.b64encode(content.digest()).decode()
        entry = json.dumps({"key": key, "integrity": integrity, "time": int(used * 1000), "size": size}, separators=(",", ":"))
        name = hashlib.sha256(key.encode()).hexdigest()
        line = "\n" + hashlib.sha1(entry.encode()).hexdigest() + "\t" + entry
        write_text(os.path.join(cache, "index-v5", name[:2], name[2:4], name[4:]), line, used)


def add_npx_tool(name, megabytes, days):
    folder = os.path.join(ROOT, "npm", "_npx", hashlib.sha1(name.encode()).hexdigest()[:16])
    package = {"dependencies": {name: "^1.0.0"}, "_npx": {"packages": [name]}}
    write_text(os.path.join(folder, "package.json"), json.dumps(package), NOW - days * DAY)
    write_sparse(os.path.join(folder, "node_modules", name, "index.js"), megabytes * MB, NOW - days * DAY)


def add_project(name, days, packages):
    folder = os.path.join(ROOT, "code", name)
    project = os.path.join(folder, f"{name}.csproj")
    write_text(project, "<Project />", NOW - days * DAY)
    cache = {
        "version": 2,
        "dgSpecHash": "a",
        "success": True,
        "projectFilePath": project,
        "expectedPackageFiles": [f"/cache/{id}/{version}/{id}.{version}.nupkg.sha512" for id, version in packages],
        "logs": [],
    }
    write_text(os.path.join(folder, "obj", "project.nuget.cache"), json.dumps(cache, indent=2), NOW - days * DAY)


def set_times():
    # Virus scanners and indexers open new files, so set the times until they stay.
    for _ in range(10):
        changed = [path for path, used in last_used.items() if abs(os.stat(path).st_atime - used) > 5]
        if not changed:
            return
        for path in changed:
            os.utime(path, (last_used[path], last_used[path]))
        time.sleep(3)


random.seed(7)
usable = add_nuget_packages()
add_nuget_downloads()
add_npm_downloads()
add_npx_tool("create-vite", 38, 70)
add_npx_tool("cowsay", 1, 120)
add_npx_tool("prettier", 22, 45)
write_sparse(os.path.join(ROOT, "home", ".gradle", "caches", "modules-2", "a.jar"), 2900 * MB, NOW)
write_sparse(os.path.join(ROOT, "home", ".cargo", "registry", "cache", "b.crate"), 760 * MB, NOW)
write_sparse(os.path.join(ROOT, "home", ".m2", "repository", "c.jar"), 410 * MB, NOW)
add_project("Shop.Web", 2, usable[:14])
add_project("Shop.Api", 5, usable[10:])
add_project("Weather", 11, usable[:6])
add_project("OldDemo", 200, usable[3:9])
set_times()
print(f"Created {len(last_used)} files in {ROOT}")
