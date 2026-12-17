"""Render a SQLite report through the published rdlnative shared library.

Usage: python3 build/check-rdlnative-sqlite.py <path to rdlnative.so|.dylib|.dll>   (from the repository root)

The library is loaded the way a foreign host loads it, and deliberately nothing else is: no sibling library is
preloaded, so rdlnative has to find e_sqlite3 and the others in RDLNATIVE_LIB_DIR by itself. A wrapper that
preloads them hides a missing registration in SetupLibraryResolver (RdlNative/RdlNativeApi.cs), and a query that
fails still renders, as a report with no rows, so the row itself is what is checked.
"""
import ctypes
import os
import shutil
import sys
import tempfile

library = os.path.abspath(sys.argv[1])
# Set before the library is loaded: it reads its own copy of the environment.
os.environ["RDLNATIVE_LIB_DIR"] = os.path.dirname(library)
if sys.platform == "linux":
    # A host such as PHP has the system's SQLite loaded already, with its symbols visible to every library loaded
    # later. e_sqlite3 must not end up calling it.
    try:
        ctypes.CDLL("libsqlite3.so.0", mode=ctypes.RTLD_GLOBAL)
    except OSError:
        print("No system libsqlite3.so.0: not checking that rdlnative works next to it.")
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
    lib.rdl_report_close(handle)
    with open("out.csv", encoding="utf-8") as f:
        csv = f.read()
    if "ALFKI" not in csv:
        sys.exit(f"rdlnative rendered the SQLite report without its data: {csv!r}")
    print("rdlnative SQLite report check passed.")
finally:
    os.chdir(start)
    shutil.rmtree(work, ignore_errors=True)
