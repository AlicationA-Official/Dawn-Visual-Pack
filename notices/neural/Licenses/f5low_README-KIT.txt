f5low 1.1.0.210+411fa03
=================

f5low.dll is the frame generation host behind OptiScaler-NR's F5Low FG output (our own pacer, gate and presenter, with
our own XeFG-compatible generator for NVIDIA GPUs). On the first run it builds its working data from libxess_fg.dll
on your PC at every start (about a tenth of a second, in memory, in the background; nothing of Intel's is written to
disk), then runs on its own.

Source: https://github.com/janblade/f5low-fg  (commit 411fa03ef32c3db21a2fae7d8db17ca42c5b0c87)
Licence: GPL-3.0 with a linking exception, see LICENSE. libxess_fg.dll is Intel's, unchanged and signed by Intel
Corporation (version 1.3.4.95); it stays under Intel's licence, see XeSS_LICENSE.txt. It is not covered by the GPL.

Files
  f5low.dll        this project
  libxess_fg.dll   Intel XeSS frame generation 1.3.4.95 (SHA-256 752B1491350A29FB2850FA4D0D14F62D79980E0B3CD067D147BB2469C1EC3182)
  LICENSE          GPL-3.0 + additional permission (section 7)
  XeSS_LICENSE.txt Intel's licence for libxess_fg.dll
  zstd_LICENSE.txt BSD notice of zstd, which f5low.dll contains (statically linked)
  kit_hashes.txt   SHA-256 of every file above (OptiScaler's package_release.ps1 checks them)

How OptiScaler uses it
  f5low.dll       -> <game>\OptiScaler\plugins\f5low.dll
  libxess_fg.dll  -> <game>\OptiScaler\libxess_fg.dll
  OptiScaler's FG Output "F5Low" then loads f5low.dll; if the own generator cannot run on your PC (older GPU, another
  vendor's GPU, a libxess_fg.dll build it does not know) it hands the frames to Intel's library instead.