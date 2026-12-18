# BFS and A* benchmark

Run the standalone benchmark from the repository root.

~~~bash
dotnet run --project tools/DungeonEscape.Benchmarks -c Release
~~~

The benchmark generates the same grids for both algorithms from seeds -317, 17, and 2026. Each grid supplies three queries: entrance to exit, entrance to its first key, and one key to another. Both search implementations must report a reachable path of the same optimal length for every query before timing begins. The 99 × 99 case uses the core generator's maximum supported dimension. Public API presets and classic-generation limits are independent of these benchmark sizes.

The program warms up each algorithm with 30 passes through the nine queries per size, then times nine samples of ten passes, alternating which algorithm runs first. The table shows mean path length and explored-node count across the nine queries. Timing is the median sample's mean time per search, including path construction and allocation. Generation and diagnostic collection are outside the timed region.

## Observed results

Measured with the Release build on Fedora Linux 44 x64, .NET SDK 10.0.115 and runtime 10.0.15, and an Intel Core i5-12450H with 12 logical processors. Tiered compilation is disabled for the benchmark executable to reduce changes in code generation between samples. The process uses ordinary OS scheduling without CPU pinning.

| Grid | Queries | Mean path length | BFS nodes | A* nodes | BFS µs | A* µs | BFS / A* time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 11 × 11 | 9 | 17.7 | 35.8 | 23.9 | 3.47 | 3.43 | 1.01 |
| 21 × 21 | 9 | 41.2 | 140.1 | 90.4 | 14.51 | 15.21 | 0.95 |
| 31 × 31 | 9 | 53.8 | 281.9 | 186.4 | 30.74 | 35.57 | 0.86 |
| 99 × 99 | 9 | 173.0 | 3,677.9 | 2,198.2 | 489.02 | 548.75 | 0.89 |

All 36 queries returned equal optimal path lengths. A* examined fewer nodes at every size. The two timings were close on the smallest grid, and BFS completed searches faster on the three larger grids in this run. The results describe these layouts and queries on one machine. Different layouts, destinations, runtime settings, or hardware can change the timings.
