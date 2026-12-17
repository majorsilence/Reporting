"""Render a SQLite report through the published rdlnative shared library.

Usage: python3 build/check-rdlnative-sqlite.py <path to rdlnative.so|.dylib|.dll>   (from the repository root)

The library is loaded the way a foreign host loads it, and deliberately nothing else is: no sibling library is
preloaded, so rdlnative has to find e_sqlite3 and the others in RDLNATIVE_LIB_DIR by itself. A wrapper that
preloads them hides a missing registration in SetupLibraryResolver (RdlNative/RdlNativeApi.cs), and a query that
fails still renders, as a report with no rows, so the row itself is what is checked.
"""
import ctypes
import os
import re
import shutil
import subprocess
import sys
import tempfile

library = os.path.abspath(sys.argv[1])
if sys.platform == "linux" and "LD_DEBUG" not in os.environ:
    # Calling into the system's copy of a library only crashes sometimes, so run the check in a child process and
    # have the dynamic linker log which library every symbol came from.
    with tempfile.TemporaryDirectory() as logs:
        child = subprocess.run([sys.executable, *sys.argv],
                               env={**os.environ, "LD_DEBUG": "bindings", "LD_DEBUG_OUTPUT": os.path.join(logs, "ld")})
        bindings = ""
        for name in os.listdir(logs):
            with open(os.path.join(logs, name), encoding="utf-8", errors="replace") as f:
                bindings += f.read()
    if child.returncode != 0:
        sys.exit(f"the check failed with exit code {child.returncode}")
    for name, prefix in (("libe_sqlite3.so", "sqlite3"), ("libHarfBuzzSharp.so", "hb_")):
        bound = set(re.findall(rf"binding file \S*/{re.escape(name)} \[\d+\] to (\S+) \[\d+\]: \w+ symbol `{prefix}", bindings))
        if {os.path.basename(path) for path in bound} != {name}:
            sys.exit(f"{name} must use its own {prefix} functions, but uses those of: {sorted(bound) or 'nothing'}")
    print("rdlnative uses its own SQLite and HarfBuzz.")
    sys.exit(0)
# Set before the library is loaded: it reads its own copy of the environment.
os.environ["RDLNATIVE_LIB_DIR"] = os.path.dirname(library)
if sys.platform == "linux":
    # A host such as PHP has the system's SQLite and HarfBuzz loaded already, with their symbols visible to every
    # library loaded later. The copies that ship with rdlnative must not end up calling them.
    for system_library in ("libsqlite3.so.0", "libharfbuzz.so.0"):
        try:
            ctypes.CDLL(system_library, mode=ctypes.RTLD_GLOBAL)
        except OSError:
            print(f"No system {system_library}: not checking that rdlnative works next to it.")
lib = ctypes.CDLL(library)
lib.rdl_report_open.restype = ctypes.c_void_p
lib.rdl_report_open.argtypes = [ctypes.c_char_p, ctypes.c_char_p]
lib.rdl_report_render_file.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_char_p]
lib.rdl_report_close.argtypes = [ctypes.c_void_p]
lib.rdl_last_error.restype = ctypes.c_char_p


def fail(message):
    sys.exit(f"{message}: {(lib.rdl_last_error() or b'').decode('utf-8', 'replace')}")


report = "PushedDataCalculatedFieldTest.rdl"
# The report names its database relative to the working directory.
work = tempfile.mkdtemp(prefix="rdlnative-check-")
start = os.getcwd()
try:
    shutil.copy(os.path.join("ReportTests", "Reports", report), work)
    shutil.copy(os.path.join("Examples", "northwindEF.db"), work)
    os.chdir(work)
    if lib.rdl_init() != 0:
        fail("rdl_init failed")
    handle = lib.rdl_report_open(report.encode(), None)
    if not handle:
        fail("rdl_report_open failed")
    if lib.rdl_report_render_file(handle, b"out.csv", b"csv") != 0:
        fail("rendering failed")
    # Text in a PDF is shaped with HarfBuzz.
    if lib.rdl_report_render_file(handle, b"out.pdf", b"pdf") != 0:
        fail("rendering to PDF failed")
    lib.rdl_report_close(handle)
    with open("out.csv", encoding="utf-8") as f:
        csv = f.read()
    if "ALFKI" not in csv:
        sys.exit(f"rdlnative rendered the SQLite report without its data: {csv!r}")
    print("rdlnative SQLite report check passed.")
finally:
    os.chdir(start)
    shutil.rmtree(work, ignore_errors=True)
