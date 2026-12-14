cmake_minimum_required(VERSION 3.25)
project(AnalyzerII VERSION 0.1.0 LANGUAGES CXX)
set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
include(CTest)
if(NOT MSVC)
  message(FATAL_ERROR "AnalyzerII is Windows-only and builds with MSVC.")
endif()
# Warnings are errors for every target, including tests and tools.
add_compile_options(/W4 /WX /permissive- /utf-8)
# The Rust static library links the release CRT (msvcrt), so every configuration uses /MD.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreadedDLL")

# Rust analysis core behind its C ABI (rust/analyzer-ffi, docs/ABI.md), built by cargo.
find_program(CARGO_EXECUTABLE cargo REQUIRED)
set(ANALYZER_CARGO_TARGET_DIR "${CMAKE_BINARY_DIR}/cargo")
if(CMAKE_BUILD_TYPE STREQUAL "Debug")
  set(ANALYZER_CARGO_PROFILE_ARGS "")
  set(ANALYZER_CARGO_PROFILE_DIR "debug")
else()
  set(ANALYZER_CARGO_PROFILE_ARGS "--release")
  set(ANALYZER_CARGO_PROFILE_DIR "release")
endif()
set(ANALYZER_FFI_LIB "${ANALYZER_CARGO_TARGET_DIR}/${ANALYZER_CARGO_PROFILE_DIR}/analyzer_ffi.lib")
file(GLOB_RECURSE ANALYZER_RUST_SOURCES CONFIGURE_DEPENDS
  "${CMAKE_CURRENT_SOURCE_DIR}/rust/*.rs" "${CMAKE_CURRENT_SOURCE_DIR}/rust/*/Cargo.toml")
add_custom_command(
  OUTPUT "${ANALYZER_FFI_LIB}"
  COMMAND "${CARGO_EXECUTABLE}" build -p analyzer-ffi --lib --locked ${ANALYZER_CARGO_PROFILE_ARGS}
          --target-dir "${ANALYZER_CARGO_TARGET_DIR}"
  WORKING_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}"
  DEPENDS ${ANALYZER_RUST_SOURCES} "${CMAKE_CURRENT_SOURCE_DIR}/Cargo.toml" "${CMAKE_CURRENT_SOURCE_DIR}/Cargo.lock"
  COMMENT "cargo build analyzer-ffi"
  VERBATIM USES_TERMINAL)
add_custom_target(analyzer_ffi_cargo DEPENDS "${ANALYZER_FFI_LIB}")
add_library(analyzer_ffi STATIC IMPORTED GLOBAL)
set_target_properties(analyzer_ffi PROPERTIES IMPORTED_LOCATION "${ANALYZER_FFI_LIB}")
target_include_directories(analyzer_ffi INTERFACE "${CMAKE_CURRENT_SOURCE_DIR}/include")
# From `cargo rustc -- --print native-static-libs`.
target_link_libraries(analyzer_ffi INTERFACE kernel32 ntdll userenv ws2_32 dbghelp synchronization)
add_dependencies(analyzer_ffi analyzer_ffi_cargo)
add_library(analyzer_native STATIC src/native/snapshot.cpp src/native/frame.cpp src/native/bmp.cpp src/native/replay.cpp
  src/native/capture.cpp src/native/windows.cpp src/native/wgc.cpp)
set_source_files_properties(src/native/wgc.cpp PROPERTIES COMPILE_OPTIONS "/external:anglebrackets;/external:W0")
target_include_directories(analyzer_native PUBLIC include)
target_link_libraries(analyzer_native PUBLIC user32 dwmapi d3d11 dxgi windowsapp)
add_library(analyzer_pipeline STATIC src/native/pipeline.cpp)
target_link_libraries(analyzer_pipeline PUBLIC analyzer_native analyzer_ffi)
add_executable(analyzer-replay tools/replay.cpp)
target_link_libraries(analyzer-replay PRIVATE analyzer_pipeline)
if(BUILD_TESTING)
  add_executable(native-tests tests/native/snapshot_tests.cpp)
  target_link_libraries(native-tests PRIVATE analyzer_native)
  add_test(NAME native.snapshot COMMAND native-tests ${CMAKE_CURRENT_SOURCE_DIR}/tests/fixtures/measurement_contract.tsv)
  add_executable(frame-tests tests/native/frame_tests.cpp)
  target_link_libraries(frame-tests PRIVATE analyzer_native)
  add_test(NAME native.frame COMMAND frame-tests ${CMAKE_CURRENT_SOURCE_DIR}/tests/fixtures/frame_contract.tsv)
  add_executable(replay-tests tests/native/replay_tests.cpp)
  target_link_libraries(replay-tests PRIVATE analyzer_native)
  add_test(NAME native.replay COMMAND replay-tests ${CMAKE_CURRENT_SOURCE_DIR}/tests/fixtures/replay/basic)
  add_executable(ffi-tests tests/native/ffi_tests.cpp)
  target_link_libraries(ffi-tests PRIVATE analyzer_pipeline)
  add_test(NAME native.ffi COMMAND ffi-tests ${CMAKE_CURRENT_SOURCE_DIR}/tests/fixtures/replay/basic)
  add_executable(capture-tests tests/native/capture_tests.cpp)
  target_link_libraries(capture-tests PRIVATE analyzer_native)
  add_test(NAME native.capture COMMAND capture-tests ${CMAKE_CURRENT_SOURCE_DIR}/tests/fixtures/replay/basic)
  add_executable(wgc-tests tests/native/wgc_tests.cpp)
  target_link_libraries(wgc-tests PRIVATE analyzer_native)
  add_test(NAME native.wgc COMMAND wgc-tests)
  set_tests_properties(native.wgc PROPERTIES SKIP_RETURN_CODE 77 TIMEOUT 20)
  add_test(NAME native.replay_tool COMMAND analyzer-replay ${CMAKE_CURRENT_SOURCE_DIR}/tests/fixtures/replay/basic)
  set_tests_properties(native.replay_tool PROPERTIES PASS_REGULAR_EXPRESSION "9b63aa42f11e0c16[
]+end_of_stream")
endif()
