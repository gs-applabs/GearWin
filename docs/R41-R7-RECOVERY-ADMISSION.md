# R4.1 — GearWin Spectrum R7 recovery (2026-12-18)

The owner supplied the verified Spectrum-R7-Recovered.zip; its exact SHA-256 is 31c3439cf6040eadb147818cd1600f61294ccc3db6f9ec366f18e3919b5fbd99. 20/20 member digests passed; GearWin.mp4 is 6,825,525 bytes, H.264/AAC, 1920x1080, 30 fps, 450 frames, 15 seconds. Video SHA-256 69d2fc00fa5794bf4ad0d57a01174bae9d96848b14b22786f2062fcfa62b5838; poster SHA-256 b4f9880a3c41ef1cda579285cc759ae88f01239c4e6fe8ba43b82904b8e92d1b. Source GW.ico blob ef2148e2e4e1210d0e6edaf7ca17429a389a98e6 matches current wpf/OptimizerWpf/AppIcon.ico on master and Claude sync.

Use the centrally maintained [exact importer](https://github.com/gs-applabs/gs-applabs/blob/cb7b7bf073a814fad33d88b3ddc04a3fec9dffc5/tools/import-r7.py) with the owner's local ZIP:
```
python /path/to/import-r7.py /path/to/Spectrum-R7-Recovered.zip --mode candidate --app GearWin --create-commit
```
It constructs a detached candidate after validating the existing icon, exact R6 master and poster, and both active R6 SHA-256 pins. It replaces the existing MP4/poster, runtime pin in IntroWindow.cs, publish pin in OptimizerWpf.csproj, and the active intro README together. No branch or worktree mutation. It stops on divergence or extra active pins. No decoder policy, security, mutex, skip, reduced motion or fallback changes. Review in an isolated worktree, then run WPF build/publish, full installer and native playback tests, including no-decoder fallback. Preserve old asset via Git history. Do not promote before shared lineup review: the common R7 opening includes an older Literature icon and unverified EnterSoftOne symbol. The recovery package is not proven identical to original December 15 R7.

Central [recovery manifest](https://github.com/gs-applabs/gs-applabs/blob/cb7b7bf073a814fad33d88b3ddc04a3fec9dffc5/docs/roadmap/R4.1/INTRO-R7-RECOVERY.json). Local portable Git bundle available; actual binary transfer to GitHub remains blocked. No R7 activation, release, or certification credit from this evidence-only commit.
