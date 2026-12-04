#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Unity 에디터가 쓰는 64비트 Mono 런타임으로 .NET 어셈블리를 돌린다.

    python unity_mono_host.py <Unity Editor 폴더> [mono 옵션...] <어셈블리.dll> [인자...]

Unity 설치의 Editor/Data/MonoBleedingEdge/bin/mono.exe는 32비트(x86)다. 실수 계산의 끝자리가
64비트인 에디터와 드물게 달라서 골든 해시가 갈린다. 에디터가 쓰는 런타임은
EmbedRuntime/mono-2.0-bdwgc.dll이고 따로 실행 파일이 없다. 그래서 64비트 파이썬이
그 DLL을 불러 mono_main을 부른다. mono 명령과 같은 인자를 받는다.

fast.py가 쓴다. 까닭과 잰 값은 Tools/fastloop/README.md '런타임'.
끝 코드: 돌린 프로그램의 끝 코드. 런타임을 못 불렀으면 2.
"""
import ctypes
import os
import struct
import sys


def die(msg: str) -> None:
    print(f"[unity_mono_host] {msg}", file=sys.stderr)
    sys.stderr.flush()
    os._exit(2)


def main() -> None:
    if len(sys.argv) < 3:
        die("쓰는 법: unity_mono_host.py <Unity Editor 폴더> [mono 옵션...] <어셈블리.dll> [인자...]")
    if struct.calcsize("P") * 8 != 64:
        die("64비트 파이썬이 필요하다 (Unity의 Mono 런타임이 64비트다)")
    mbe = os.path.join(sys.argv[1], "Data", "MonoBleedingEdge")
    runtime = os.path.join(mbe, "EmbedRuntime", "mono-2.0-bdwgc.dll")
    if not os.path.isfile(runtime):
        die(f"Mono 런타임이 없다: {runtime}")

    os.add_dll_directory(os.path.dirname(runtime))
    mono = ctypes.CDLL(runtime)
    # 기본 클래스 라이브러리(lib/mono)와 설정(etc/mono)의 위치. mono.exe는 제 위치에서 찾지만 여기서는 알려 줘야 한다.
    mono.mono_set_dirs.argtypes = [ctypes.c_char_p, ctypes.c_char_p]
    mono.mono_set_dirs.restype = None
    mono.mono_set_dirs(os.path.join(mbe, "lib").encode("utf-8"), os.path.join(mbe, "etc").encode("utf-8"))

    # mono_main은 argv를 UTF-8로 읽는다(한글 경로가 그대로 간다).
    args = ["mono"] + sys.argv[2:]
    argv = (ctypes.c_char_p * (len(args) + 1))()
    for i, a in enumerate(args):
        argv[i] = a.encode("utf-8")
    argv[len(args)] = None
    mono.mono_main.argtypes = [ctypes.c_int, ctypes.POINTER(ctypes.c_char_p)]
    mono.mono_main.restype = ctypes.c_int
    code = mono.mono_main(len(args), argv)
    sys.stdout.flush()
    sys.stderr.flush()
    os._exit(code)  # 런타임이 남긴 스레드를 기다리지 않고 끝낸다


if __name__ == "__main__":
    main()
