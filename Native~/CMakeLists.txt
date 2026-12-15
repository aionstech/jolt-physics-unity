cmake_minimum_required(VERSION 3.20)
project(JoltUnity CXX)

# Jolt's own options: no GPU compute, no tools, smallest shippable build
set(TARGET_UNIT_TESTS OFF CACHE BOOL "" FORCE)
set(TARGET_HELLO_WORLD OFF CACHE BOOL "" FORCE)
set(TARGET_PERFORMANCE_TEST OFF CACHE BOOL "" FORCE)
set(TARGET_SAMPLES OFF CACHE BOOL "" FORCE)
set(TARGET_VIEWER OFF CACHE BOOL "" FORCE)
set(ENABLE_INSTALL OFF CACHE BOOL "" FORCE)
set(ENABLE_OBJECT_STREAM OFF CACHE BOOL "" FORCE)
set(GENERATE_DEBUG_SYMBOLS OFF CACHE BOOL "" FORCE)
set(INTERPROCEDURAL_OPTIMIZATION OFF CACHE BOOL "" FORCE)
set(FLOATING_POINT_EXCEPTIONS_ENABLED OFF CACHE BOOL "" FORCE)
foreach(api DX12 VK MTL WGPU)
	set(JPH_USE_${api} OFF CACHE BOOL "" FORCE)
endforeach()

set(CMAKE_POSITION_INDEPENDENT_CODE ON) # Linux test .so links the static Jolt lib
add_subdirectory(${JOLT_ROOT}/Build Jolt)

add_library(JoltUnity SHARED JoltUnity.cpp)
target_link_libraries(JoltUnity PRIVATE Jolt) # Jolt's PUBLIC defines keep headers and library in sync
set_target_properties(JoltUnity PROPERTIES PREFIX "" CXX_VISIBILITY_PRESET hidden)
if(MINGW)
	# One self-contained DLL: no libstdc++/libgcc/winpthread DLLs to ship
	target_link_options(JoltUnity PRIVATE -static -static-libgcc -static-libstdc++)
endif()

if(NOT WIN32)
	add_executable(selftest selftest.c)
	set_source_files_properties(selftest.c PROPERTIES LANGUAGE CXX)
	target_link_libraries(selftest PRIVATE JoltUnity m)
endif()
