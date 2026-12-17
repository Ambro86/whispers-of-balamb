cmake_minimum_required(VERSION 3.20)
project(FF8ReloadedBootstrap LANGUAGES C CXX)

if(NOT MSVC OR NOT CMAKE_SIZEOF_VOID_P EQUAL 4)
    message(FATAL_ERROR "Choose the Visual Studio Win32 generator for FFVIII Remastered.")
endif()

add_library(dinput8 SHARED dinput8.cpp dinput8.def)
target_compile_features(dinput8 PRIVATE cxx_std_17)
set_property(TARGET dinput8 PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded")
target_compile_options(dinput8 PRIVATE /W4)

add_executable(ff8-navigation-tests EXCLUDE_FROM_ALL tests/NavigationPadTests.cpp)
target_compile_features(ff8-navigation-tests PRIVATE cxx_std_17)
target_compile_options(ff8-navigation-tests PRIVATE /W4)

set(FF8_MINHOOK_SOURCE "" CACHE PATH "MinHook 1.3.4 source directory")
if(FF8_MINHOOK_SOURCE)
    add_library(ff8-menu-capture SHARED MenuCapture.cpp MenuCapture.def
        "${FF8_MINHOOK_SOURCE}/src/buffer.c"
        "${FF8_MINHOOK_SOURCE}/src/hook.c"
        "${FF8_MINHOOK_SOURCE}/src/trampoline.c"
        "${FF8_MINHOOK_SOURCE}/src/hde/hde32.c")
    target_include_directories(ff8-menu-capture PRIVATE "${FF8_MINHOOK_SOURCE}/include")
    target_compile_features(ff8-menu-capture PRIVATE cxx_std_17)
    set_property(TARGET ff8-menu-capture PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded")
    add_library(ff8-access-options SHARED Options.cpp NavigationPad.cpp SonyReader.cpp Options.def
        "${FF8_MINHOOK_SOURCE}/src/buffer.c"
        "${FF8_MINHOOK_SOURCE}/src/hook.c"
        "${FF8_MINHOOK_SOURCE}/src/trampoline.c"
        "${FF8_MINHOOK_SOURCE}/src/hde/hde32.c")
    target_include_directories(ff8-access-options PRIVATE "${FF8_MINHOOK_SOURCE}/include")
    target_compile_features(ff8-access-options PRIVATE cxx_std_17)
    target_link_libraries(ff8-access-options PRIVATE opengl32 gdi32 user32 setupapi hid)
    set_property(TARGET ff8-access-options PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded")
endif()

