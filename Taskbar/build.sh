#!/bin/bash
# Builds the part of PillDock that runs inside Explorer, for Intel and AMD (PillDock.Taskbar.dll) and for ARM (PillDock.Taskbar.arm64.dll),
# with llvm-mingw (github.com/mstorsjo/llvm-mingw).
#   CC_DIR=<unpacked llvm-mingw> ./build.sh        the library itself
#   CC_DIR=<unpacked llvm-mingw> ./build.sh dev    also the test window and the layout reader, into ../obj/taskbar
set -e; cd "$(dirname "$0")"; B="${CC_DIR:?set CC_DIR to the llvm-mingw folder}/bin/x86_64-w64-mingw32-"; O=../obj/taskbar; mkdir -p $O
F="-std=c++20 -O2 -municode -fms-extensions -fno-exceptions -fno-rtti -static -s -Wall -Wextra -Wno-unused-parameter -Wno-missing-field-initializers -Wno-cast-function-type -Wno-dll-attribute-on-redeclaration -DUNICODE -D_UNICODE -DWINVER=0x0A00 -D_WIN32_WINNT=0x0A00"
L="-lole32 -loleaut32 -lruntimeobject -luuid -luser32 -lgdi32 -ldwmapi -lshell32 -ladvapi32 -lcomctl32 -lshcore -Wl,--no-insert-timestamp"
"${B}clang++" $F -shared bar.cpp -o PillDock.Taskbar.dll $L & "$CC_DIR/bin/aarch64-w64-mingw32-clang++" $F -shared bar.cpp -o PillDock.Taskbar.arm64.dll $L; wait
if [ "$1" = dev ]; then
  "${B}clang++" $F -shared dev/reader.cpp -o $O/reader.dll $L & "${B}clang++" $F dev/read.cpp -o $O/read.exe $L &
  (cd dev && "${B}windres" stage.rc ../$O/stage.o); "${B}clang++" $F dev/stage.cpp $O/stage.o -o $O/stage.exe $L; "${B}clang++" $F dev/on.cpp -o $O/on.exe $L; wait
fi
