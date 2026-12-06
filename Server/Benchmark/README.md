# Local server benchmark

This runs the matchmaker and separate Unity room processes on your Mac. It's the same connection path as an online match, with the gateway and room ports bound to loopback.

## Automated stress sweep

Install **Mac Dedicated Server Build Support** for Unity 6000.3.28f1, then choose **Tools → Feral Fighter → Build Benchmark Server and Client**. Rebuild both after changing the game. From the repo root run:

```sh
python3 Server/Benchmark/local_benchmark.py stress
```

The sweep starts a fresh local gateway, runs 1, 2, 3, then 4 concurrent public matches with four headless Unity clients per room, and shuts down the processes it launched. Stop any manual benchmark gateway before running it. A shorter run is `stress --rooms 1 4 --seconds 10`.

The clients use the regular WebSocket relay and NGO protocol. They ready automatically and send movement, jump, attack, and transform requests through the normal gameplay RPCs. Measurements count intervals when every requested room is in combat with four players sending commands. The default is 15 seconds of concurrent combat per scenario. If combat ends too early or a client disconnects, the run reports a failure and retains the logs. Use `--seconds` for a different combat window and `--timeout` to allow more time for startup and round transitions.

The run directory under `.feral-benchmark/` contains `comparison.json`, server CPU/RSS CSVs, sent input RPCs per second, and per-client logs. Client processes are excluded from the measured server process tree. They still compete for the Mac's CPU and memory. For capacity sizing, run equivalent clients on a separate load-generator machine against a matching Linux stack and repeat the measurements on the target architecture.

## First run

1. In Unity Hub, open **Installs → 6000.3.28f1 → Add Modules** and add **Mac Dedicated Server Build Support**. Open the project and choose **Tools → Feral Fighter → Build Local Benchmark Server**. The command builds the macOS Mono server into `.feral-benchmark/FeralBenchmarkServer.app` and restores the project's server backend setting afterward.
2. From the repo root, start the gateway with Python 3.9+ and a .NET SDK that can build .NET 8. Leave this terminal running.

   ```sh
   python3 Server/Benchmark/local_benchmark.py serve
   ```

   The script uses `dotnet` from your PATH or `~/.dotnet/dotnet`. Use `--server /absolute/path/to/server` for an existing executable or macOS app. `--max-rooms` sets the local room limit. Ctrl+C stops the gateway and its room processes.

3. In Unity Play Mode or a desktop **Development Build**, go to **Options → Servers → Change Server** and select **Local Benchmark** (`http://127.0.0.1:18774`). **Check Connection** should report **Available**. The Editor and desktop Development Builds allow this plain HTTP endpoint on loopback. Release and WebGL clients require HTTPS.
4. For a quick load test, use **Play Game → Custom Game → Start Custom Game**, choose **Connection: Online**, set up a named player and bots, open the lobby and play. You can also open an all-bot custom lobby to spectate. Use separate standalone Development Build launches for simultaneous rooms. Each custom host request creates a new room.

## Measure

Run the sampler from a second terminal. CPU is measured from the change in process CPU time and expressed in logical cores. Memory is resident set size (RSS) in MiB. CSV rows separate the matchmaker from the Unity child process totals. The JSON includes mean, p95 and peak.

```sh
python3 Server/Benchmark/local_benchmark.py sample idle --seconds 120
python3 Server/Benchmark/local_benchmark.py sample one-active-match --seconds 180
python3 Server/Benchmark/local_benchmark.py sample two-active-matches --seconds 180
```

Run the first command with the gateway idle. Run the next two while playing one and two rooms respectively. Repeat with the same arena, match duration and human/bot mix, then sample the idle gateway again after the rooms exit. Output goes into `.feral-benchmark/`. Samples include the matchmaker and its child processes, so client and Editor CPU/RSS are outside the totals. Those apps still compete for resources when they share the same machine. Summed RSS can count shared memory more than once.

Before sizing EC2, repeat the same scenarios on a matching Linux dedicated-server build and target architecture. Use measured p95 and peak CPU/RSS at the planned room count, account for the OS and proxy, and include headroom. macOS Mono numbers are useful for local comparisons and preliminary sizing.
