cmake_minimum_required(VERSION 3.22)
project(RelayOpus LANGUAGES C)

# Opus otherwise detects the host CPU when building the second macOS slice.
set(CMAKE_SYSTEM_PROCESSOR "${ARS_CPU}")
set(CMAKE_POSITION_INDEPENDENT_CODE ON)
set(OPUS_STATIC_RUNTIME ON CACHE BOOL "")
set(OPUS_BUILD_SHARED_LIBRARY OFF CACHE BOOL "")
set(OPUS_BUILD_TESTING OFF CACHE BOOL "")
set(OPUS_BUILD_PROGRAMS OFF CACHE BOOL "")
if(ARS_CPU STREQUAL "aarch64")
  set(OPUS_PRESUME_NEON ON CACHE BOOL "")
  set(OPUS_MAY_HAVE_NEON OFF CACHE BOOL "")
elseif(ARS_CPU STREQUAL "x86_64")
  # Keep the compatible edition usable on pre-AVX x64 CPUs.
  set(OPUS_X86_PRESUME_SSE4_1 OFF CACHE BOOL "")
  set(OPUS_X86_PRESUME_AVX2 OFF CACHE BOOL "")
endif()

# Keep the subproject in the generated Visual Studio solution. Building the
# default target lets CMake resolve its nested opus/opus.vcxproj path.
add_subdirectory("${ARS_OPUS_SOURCE}" opus)
if(ARS_CPU STREQUAL "aarch64" AND HAVE_ARM_NEON_H)
  # On ARM64 NEON is baseline. With runtime dispatch disabled libopus 1.6.1
  # still guards its NEON prototypes behind these two feature macros.
  target_compile_definitions(opus PRIVATE OPUS_ARM_MAY_HAVE_NEON OPUS_ARM_MAY_HAVE_NEON_INTR)
endif()
target_sources(opus PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/control.c")
set_target_properties(opus PROPERTIES
  ARCHIVE_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/out"
  ARCHIVE_OUTPUT_DIRECTORY_RELEASE "${CMAKE_BINARY_DIR}/out")
