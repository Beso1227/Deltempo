# Deltempo Performance & Benchmark Guide

## 0. Baseline & Guardrails (Phase 0)

Pinned build governance — single source of truth, do not override per-project:

| Guardrail | Value | Source |
| --- | --- | --- |
| .NET SDK | `11.0.101` (`rollForward: latestFeature`, `allowPrerelease: false`) | `global.json` |
| Central Package Management | `ManagePackageVersionsCentrally=true` | `Directory.Packages.props` |
| Nullable / Warnings-as-errors / Deterministic | `true` / `true` / `true` | `Directory.Build.props` |
| Version | `4.1.0` | `Directory.Build.props` |

### Recorded baseline (before Phase 1 hot-path work)

Captured on .NET 10 (pre-upgrade baseline), Windows, `-c Release`:

```powershell
dotnet build deltempo.sln -c Release          # 0 Warning(s), 0 Error(s)
# MTP: the .NET 11 SDK cannot drive xunit.v3 via `dotnet test`; invoke the test exe.
./tests/Deltempo.Tests/bin/Release/net11.0-windows/Deltempo.Tests.exe --filter "Category!=Benchmark&Category!=FuzzDeep"
```

| Metric | Baseline |
| --- | --- |
| Build warnings / errors | **0 / 0** |
| Test suite (`Category!=Benchmark&Category!=FuzzDeep`) | **894 passed, 0 failed, 0 skipped** |
| Test duration | ~25 s |
| Scan throughput (GB/s) | see §2 — re-measure with `scripts/benchmark.ps1` |
| Clean throughput (items/s) | ~4,000 - 8,500 files/s (NVMe) — §2.1 |
| Memory working-set delta | 25 - 90 ms sweep — §2.2 |
| Single-file publish size | re-measure via `scripts/build_release_exe.ps1` |

### .NET 11 re-baseline (2026-12-12, SDK 11.0.101)

Measured after the .NET 10 → .NET 11 upgrade, on the same working
tree used for the immediate pre-upgrade .NET 10 gate run. The table above is kept as
the historical record and is not rewritten.

| Metric | .NET 11 measurement |
| --- | --- |
| Build warnings / errors | **0 / 0** — the 196 former `xUnit1051` warnings were fixed at their call sites (`TestContext.Current.CancellationToken` threaded) and the Tests-csproj demotion removed the same day; see its governance comment |
| Test suite (`Category!=Benchmark&Category!=FuzzDeep`) | **1989 total — 1986 passed, 0 failed, 3 skipped** (~21 s; two consecutive runs, identical counts). Pre-upgrade .NET 10 run on the same tree: identical counts — the upgrade changed no test outcomes. *Dated pre-AI-Clean .NET 11 re-baseline measurement (2026-12-12), kept as the historical record; the suite has grown since, so this row is not a current count.* |
| Benchmarks (`Category=Benchmark`) | **5/5 passed** (~16 s): memory telemetry 0.4 s, duplicate scan 0.7 s, parallel clean 1.7 s, SHA-256/BLAKE3 comparison 2.3 s, scan+clean throughput 15.4 s (durations from `--output Detailed`; per-test `ITestOutputHelper` throughput lines are not rendered by the MTP terminal reporter) |
| Coverage | Cobertura generated — `Microsoft.NET.Test.Sdk` 18.13.0 + `Microsoft.Testing.Extensions.CodeCoverage` 18.12.0 verified as a working pair |
| Publish (`scripts/build_release_exe.ps1`) | `Deltempo.exe` 75.42 MB, `deltempo_cli.exe` 73.79 MB (win-x64); arm64 71.21 / 69.64 MB; unsigned MSIX x64 70.12 MB / arm64 64.82 MB |

**Regression discipline:** any Phase 1+ change that moves these numbers >10% in the wrong
direction is a regression. Benchmarks are excluded from CI (`Category!=Benchmark&Category!=FuzzDeep`) and must be
run explicitly:

```powershell
./tests/Deltempo.Tests/bin/Release/net11.0-windows/Deltempo.Tests.exe --filter "Category=Benchmark"
```

Vulnerability and currency audits both run read-only in CI (`dotnet list package --vulnerable`,
`dotnet list package --outdated`); neither can fail the build on its own.

### Phase 1 (hot-path) — changes applied & measured results

| Area | Change | Measured outcome |
| --- | --- | --- |
| `ProtectionPolicy`, `FileSafetyEngine`, `LargeFileHunterService` | 8 read-only `HashSet<string>` → `FrozenSet<string>` (`ToFrozenSet`, `OrdinalIgnoreCase`) | Locked mutable custom-exclusion sets stay `HashSet`; zero safety-tier behavior change (894 tests green) |
| `DuplicateFileService` | Header + full hash use static `SHA256.HashData` (no per-file `SHA256` instance, pooled stream buffer) | Duplicate scan **0.43s → 0.28s (922 → 1,453 files/s)** on the 400-file synthetic corpus |
| `VolumeScanCoordinator` | `SemaphoreSlim` + one `Task.Run` per item → `Parallel.ForEachAsync` bounded per volume | No per-item `Task` allocation; DOP-per-volume contract preserved (tests assert `≤ 2`) |
| `src/Deltempo.Core/Update` | Reflection-based `JsonSerializer` → source-generated `UpdateJsonContext` | Compile-time serializer metadata; Core stays NativeAOT/trimming-friendly |

#### BLAKE3 evaluation (rejected on measured evidence)

`Blake3` 3.0.2 was benchmarked against hardware-accelerated SHA-256 (`DuplicateScanBenchmarks`,
i7-12700H / SHA-NI + AVX2, median of 5 warmed iterations):

| Path | SHA-256 | BLAKE3 | Ratio |
| --- | --- | --- | --- |
| Full-file hash, 64 MB | 1723 MB/s | 1410 MB/s | **0.82x** (BLAKE3 slower) |
| Header stage, 4 KB × 2,000 ops | 4.5 ms | 10.7 ms | **0.42x** (BLAKE3 2.4x slower) |

**Decision:** production hashing stays on SHA-256. The 4 KB header stage is the highest-call-count
path (every size-colliding candidate), so BLAKE3 there would be a ~2.4x regression — failing the
Phase 1 success criterion of *faster* scans. `Blake3` is retained as a **test-only** reference so the
comparison can be re-run on non-SHA-NI hardware, where the result may invert. Re-evaluate only if
profiling targets CPUs without SHA extensions.

---

## 1. Benchmark Methodology

Deltempo achieves high throughput through deterministic Windows-native engineering rather than heuristic approximations.

Benchmarks reside under `tests/Deltempo.Tests/CleanEngineBenchmarks.cs` and `tests/Deltempo.Tests/MemoryOptimizerBenchmarks.cs`, tagged with `[Trait("Category", "Benchmark")]`.

---

## 2. Core Benchmark Suites

### 2.1 Parallel Deletion Engine (`CleanEngineBenchmarks.cs`)

* **Scenario**: 1,500 stale files (8 KB payload each) distributed across 50 nested subfolders.
* **Test Action**: Executes `CleanerService.CleanFolderAsync` with parallel deletion workers.
* **Observed Metrics**:
  * **Throughput**: ~4,000 - 8,500 files/sec on modern NVMe SSDs.
  * **Bandwidth**: >30-65 MB/sec metadata and payload deletion rate.
  * **Correctness Check**: Every test asserts zero orphaned files and exact byte counts matching expectation.

### 2.2 Native Memory Engine (`MemoryOptimizerBenchmarks.cs`)

* **Scenario**: Global NT working set reduction across all non-whitelisted processes using `ntdll!NtSetSystemInformation`.
* **Observed Metrics**:
  * **Latency**: Working set sweep completes within 25 - 90 ms.
  * **Process Trim Count**: Safely iterates running user processes without touching whitelisted system processes (`csrss.exe`, `lsass.exe`, `explorer.exe`).
  * **Allocation Profile**: Zero GC pressure during polling loops due to frozen brush reuse.

---

## 3. Key High-Performance Engineering Patterns

1. **Frozen Brushes for UI Telemetry**:
   UI telemetry gauges refresh every 1,000 ms. Creating new `SolidColorBrush` instances on each tick causes continuous Gen0 garbage collection churn. All brushes are created with `.Freeze()`:

   ```csharp
   private static readonly Brush HighUsageBrush = CreateFrozenBrush("#EF4444");
   private static readonly Brush NormalUsageBrush = CreateFrozenBrush("#00F2B0");
   ```

2. **Bounded Concurrency in Deletion Engine**:
   Rather than unconstrained `Task.Run` loops that exhaust thread pools and thrash storage controllers, the parallel engine bounds concurrent disk operations:

   ```csharp
   int maxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8);
   ```

3. **Stateless Canonical Path Validation**:
   Path comparisons use `StringComparison.OrdinalIgnoreCase` with zero regex overhead and early boundary length checks.
