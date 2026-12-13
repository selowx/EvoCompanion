# AC EVO shared memory sources

`acevo_shared_memory_wrapper.hpp` in this folder is sourced from the MIT-licensed [`dSyncro/acevo-shared-memory`](https://github.com/dSyncro/acevo-shared-memory) project (reflecting Kunos's AC EVO shared memory documentation, `#pragma pack(4)`, `SPageFilePhysics`, `SPageFileGraphicEvo`, `SPageFileStaticEvo`).

Rules:
- AI agents must translate structs **only** from `acevo_shared_memory_wrapper.hpp` (or a newer official Kunos header placed in this folder). Never guess them from ACC or AC1 layouts.
- Always verify live buffer sizes and field signs/scales against your installed AC EVO build using `tools/EvoCompanion.Probe` in M6 and record results in `FIELD_VERIFICATION.md`.
- When AC EVO updates: update the header here, update `Telemetry.AcEvo/Interop/*` and `AcEvoConstants` sizes, re-run the size tests, and re-verify `FIELD_VERIFICATION.md`.
