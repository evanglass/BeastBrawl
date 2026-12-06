#!/usr/bin/env python3
"""Run the loopback matchmaker and sample its local process tree on macOS/Linux."""

import argparse
import csv
from datetime import datetime
import json
import math
import os
from pathlib import Path
import platform
import plistlib
import shutil
import signal
import socket
import statistics
import subprocess
import sys
import time
from urllib.error import URLError
from urllib.request import urlopen

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / ".feral-benchmark"
PID_FILE = OUTPUT / "matchmaker.pid"
PROJECT = ROOT / "Server/Matchmaker/Matchmaker.csproj"
ENDPOINT = "http://127.0.0.1:18774"
SERVER_BUILD = OUTPUT / "FeralBenchmarkServer.app"
CLIENT_BUILD = OUTPUT / "FeralBenchmarkClient.app"


def find_dotnet():
    dotnet = shutil.which("dotnet") or Path.home() / ".dotnet/dotnet"
    if not Path(dotnet).is_file():
        raise SystemExit("Install the .NET 8 SDK or make dotnet available on PATH.")
    return str(dotnet)


def game_executable(path):
    path = path.expanduser().resolve()
    if path.is_dir():
        metadata = path / "Contents/Info.plist"
        if metadata.is_file():
            try:
                with metadata.open("rb") as info:
                    executable = plistlib.load(info)["CFBundleExecutable"]
            except (OSError, ValueError, KeyError) as error:
                raise SystemExit(f"Could not read the Unity app executable from {metadata}: {error}")
            path = path / "Contents/MacOS" / executable
        elif (path / "UnityPlayer.dylib").is_file() and (path / "Data").is_dir():
            # Unity's macOS Dedicated Server is a console build, even with an .app output name.
            executables = [entry for entry in path.iterdir()
                           if entry.is_file() and not entry.suffix and os.access(entry, os.X_OK)]
            if len(executables) != 1:
                raise SystemExit(f"Could not identify the server executable in {path}. Pass it directly with --server.")
            path = executables[0]
    if not path.is_file() or not os.access(path, os.X_OK):
        raise SystemExit(f"Game executable unavailable: {path}. Build it from Unity first.")
    return path


def serve(args):
    server = game_executable(args.server)
    dotnet = find_dotnet()
    build = OUTPUT / "matchmaker"
    subprocess.run([dotnet, "build", str(PROJECT), "-c", "Release", "-o", str(build)], check=True)
    environment = dict(os.environ, FERAL_GAME_SERVER=str(server),
                       FERAL_MATCHMAKER_URL=ENDPOINT,
                       FERAL_FIRST_ROOM_PORT=str(args.first_room_port),
                       FERAL_MAX_ROOMS=str(args.max_rooms))
    environment.setdefault("DOTNET_ROLL_FORWARD", "Major")
    # Reserve the PID file before starting. A second invocation can't overwrite a running session.
    try:
        descriptor = PID_FILE.open("x", encoding="ascii")
    except FileExistsError:
        raise SystemExit(f"PID file already exists: {PID_FILE}. Remove it only after checking the previous matchmaker is stopped.")
    with descriptor as record:
        try:
            with subprocess.Popen([dotnet, str(build / "Matchmaker.dll")], env=environment, cwd=ROOT) as process:
                record.write(f"{process.pid}\n")
                record.flush()
                print(f"Local endpoint: http://127.0.0.1:18774 · matchmaker PID {process.pid}", flush=True)

                def stop(_signum, _frame):
                    if process.poll() is None:
                        process.terminate()

                previous = signal.signal(signal.SIGTERM, stop)
                try:
                    return process.wait()
                except KeyboardInterrupt:
                    stop(None, None)
                    process.wait(timeout=20)
                    return 0
                finally:
                    signal.signal(signal.SIGTERM, previous)
        finally:
            PID_FILE.unlink(missing_ok=True)


def cpu_seconds(value):
    days, separator, clock = value.partition("-")
    result = int(days) * 86400 if separator else 0
    for units, part in enumerate(reversed((clock if separator else days).split(":"))):
        result += float(part) * 60 ** units
    return result


def snapshot(root):
    result = subprocess.run(["ps", "-axo", "pid=,ppid=,time=,rss="], check=True, text=True, capture_output=True)
    processes = {}
    children = {}
    for line in result.stdout.splitlines():
        pid, parent, cpu, rss = line.split()
        pid, parent = int(pid), int(parent)
        processes[pid] = (cpu_seconds(cpu), int(rss))
        children.setdefault(parent, []).append(pid)

    if root not in processes:
        raise SystemExit(f"Matchmaker PID {root} has stopped.")
    included = [root]
    for pid in included:
        included.extend(children.get(pid, ()))
    return {pid: processes[pid] for pid in included}


def summarize(values):
    ordered = sorted(values)
    return {"mean": round(statistics.mean(ordered), 3),
            "p95": round(ordered[math.ceil(len(ordered) * .95) - 1], 3),
            "peak": round(ordered[-1], 3)}


def sample(args):
    root = args.pid
    if root is None:
        if not PID_FILE.is_file():
            raise SystemExit("Start the local matchmaker first, or pass its PID with --pid.")
        root = int(PID_FILE.read_text().strip())
    stamp = datetime.now().astimezone().strftime("%Y%m%d-%H%M%S")
    path = OUTPUT / f"{stamp}-{args.scenario}.csv"
    collect(root, path, args.scenario, args.seconds, args.interval)


def collect(root, path, scenario, seconds, interval, workload=None, timeout=None, expected_rooms=0):
    rows = []
    start = previous_time = time.monotonic()
    previous = snapshot(root)
    previous_commands = workload() if workload else 0
    if len(previous) - 1 < expected_rooms:
        previous_commands = None
    active_seconds = 0.

    with path.open("x", newline="", encoding="utf-8") as output:
        fields = ["elapsed_seconds", "active_seconds", "matchmaker_cpu_cores", "room_cpu_cores", "stack_cpu_cores",
                  "matchmaker_rss_mib", "room_rss_mib", "stack_rss_mib", "child_processes"]
        if workload:
            fields.append("client_commands_per_second")
        writer = csv.DictWriter(output, fieldnames=fields)
        writer.writeheader()
        while active_seconds < seconds:
            if timeout is not None and previous_time - start >= timeout:
                raise SystemExit(f"{scenario}: only {active_seconds:.1f}s of simultaneous combat. See {path.parent} for client logs.")
            time.sleep(min(interval, max(.05, seconds - active_seconds)))
            current = snapshot(root)
            now = time.monotonic()
            commands = workload() if workload else 0
            if len(current) - 1 < expected_rooms:
                commands = None
            elapsed = now - previous_time
            if commands is None or previous_commands is None:
                previous, previous_time, previous_commands = current, now, commands
                continue
            active_seconds += elapsed
            cpu = {pid: max(0, seconds - previous.get(pid, (0, 0))[0]) / (now - previous_time)
                   for pid, (seconds, _) in current.items()}
            room_cpu = sum(value for pid, value in cpu.items() if pid != root)
            room_rss = sum(rss for pid, (_, rss) in current.items() if pid != root) / 1024
            matchmaker_rss = current[root][1] / 1024
            row = {"elapsed_seconds": round(now - start, 3), "active_seconds": round(active_seconds, 3),
                   "matchmaker_cpu_cores": round(cpu[root], 3), "room_cpu_cores": round(room_cpu, 3),
                   "stack_cpu_cores": round(cpu[root] + room_cpu, 3),
                   "matchmaker_rss_mib": round(matchmaker_rss, 3), "room_rss_mib": round(room_rss, 3),
                   "stack_rss_mib": round(matchmaker_rss + room_rss, 3), "child_processes": len(current) - 1}
            if workload:
                row["client_commands_per_second"] = round((commands - previous_commands) / elapsed, 3)
            rows.append(row)
            writer.writerow(row)
            output.flush()
            previous, previous_time, previous_commands = current, now, commands

    git_version = subprocess.check_output(["git", "describe", "--always", "--dirty"], cwd=ROOT, text=True).strip()
    summary = {"scenario": scenario, "samples": len(rows), "interval_seconds": interval,
               "measured_combat_seconds" if workload else "measured_seconds": round(active_seconds, 3),
               "duration_seconds": rows[-1]["elapsed_seconds"], "platform": platform.platform(),
               "architecture": platform.machine(), "logical_cpus": os.cpu_count(), "source_tree": git_version,
               "matchmaker_pid": root, "cpu_units": "one core = 100% of one logical CPU",
               "rss_note": "Summed RSS can count shared pages more than once. Short-lived processes between samples may be missed."}
    for metric in rows[0]:
        if metric.endswith(("_cores", "_mib", "_per_second")):
            summary[metric] = summarize([row[metric] for row in rows])
    metadata = path.with_suffix(".json")
    metadata.write_text(json.dumps(summary, indent=2) + "\n")
    print(f"Samples: {path}\nSummary: {metadata}")
    print(json.dumps({key: summary[key] for key in ("stack_cpu_cores", "stack_rss_mib")}, indent=2))
    return summary


def stop_processes(processes, timeout=20):
    for process in processes:
        if process.poll() is None:
            process.terminate()
    deadline = time.monotonic() + timeout
    for process in processes:
        try:
            process.wait(timeout=max(.1, deadline - time.monotonic()))
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()


def start_matchmaker(server, directory, max_rooms):
    if PID_FILE.exists():
        raise SystemExit("A benchmark matchmaker is already running or left a PID file. Stop it before running the sweep.")
    with socket.socket() as listener:
        try:
            listener.bind(("127.0.0.1", 18774))
        except OSError as error:
            raise SystemExit(f"The benchmark endpoint {ENDPOINT} is already in use: {error}")
    with (directory / "matchmaker.log").open("w") as log:
        return subprocess.Popen([sys.executable, str(Path(__file__).resolve()), "serve", "--server", str(server),
                                 "--max-rooms", str(max_rooms)], stdout=log, stderr=subprocess.STDOUT,
                                start_new_session=True)


def wait_for_gateway(gateway, directory):
    deadline = time.monotonic() + 60
    while time.monotonic() < deadline and gateway.poll() is None:
        try:
            with urlopen(ENDPOINT + "/health", timeout=1) as response:
                health = json.load(response)
            if health.get("service") == "feral-matchmaker" and health.get("status") == "ok" and PID_FILE.is_file():
                return int(PID_FILE.read_text().strip())
        except (URLError, TimeoutError, ValueError, OSError):
            pass
        time.sleep(.25)
    raise SystemExit(f"The benchmark gateway did not start. See {directory / 'matchmaker.log'}.")


def start_clients(client, count, directory, players):
    for i in range(count * 4):
        name = f"Load{i + 1:02}"
        state = directory / f"{name}.json"
        log_path = directory / f"{name}.log"
        with (directory / f"{name}-console.log").open("w") as console:
            process = subprocess.Popen([
                str(client), "-batchmode", "-nographics", "-logFile", str(log_path),
                "-feral-server-url", ENDPOINT, "-feral-benchmark-client", name, str(state), str(i)
            ], stdout=console, stderr=subprocess.STDOUT, start_new_session=True)
        players[name] = (process, state, log_path)


def workload_checker(players, expected_rooms):
    last_commands = {}

    def check():
        rooms = {}
        commands = {}
        for name, (process, path, log) in players.items():
            if process.poll() is not None:
                raise SystemExit(f"{name} exited with code {process.returncode}. See {log}.")
            if not path.exists() or time.time() - path.stat().st_mtime > 5:
                continue
            with path.open() as state_file:
                state = json.load(state_file)
            if state.get("error"):
                raise SystemExit(f"{name}: {state['error']} See {log}.")
            if state.get("phase") in {"Aborted", "MatchFinished"}:
                raise SystemExit(f"{name} reported {state['phase']} before the sample was complete. See {log}; try a shorter --seconds window.")
            if state.get("phase") != "Fighting" or not state.get("room"):
                continue
            rooms.setdefault(state["room"], set()).add(name)
            commands[name] = state.get("commands", 0)

        active = (len(rooms) == expected_rooms and
                  all(set(room.split(",")) == members and len(members) == 4 for room, members in rooms.items()) and
                  all(count > last_commands.get(name, 0) for name, count in commands.items()))
        last_commands.update(commands)
        return sum(commands.values()) if active else None

    return check


def wait_for_rooms_to_exit(root):
    deadline = time.monotonic() + 20
    while len(snapshot(root)) > 1:
        if time.monotonic() >= deadline:
            raise SystemExit("Unity room processes did not exit after the clients disconnected. See matchmaker.log.")
        time.sleep(.25)


def stress(args):
    server = game_executable(args.server)
    client = game_executable(args.client)
    if server == client:
        raise SystemExit("The benchmark requires separate dedicated-server and client executables.")
    stamp = datetime.now().astimezone().strftime("%Y%m%d-%H%M%S")
    directory = OUTPUT / f"{stamp}-stress"
    directory.mkdir()
    gateway = start_matchmaker(server, directory, max(args.rooms))
    summaries = []
    try:
        root = wait_for_gateway(gateway, directory)
        for count in args.rooms:
            name = f"{count}-matches"
            scenario = directory / name
            scenario.mkdir()
            players = {}
            print(f"Starting {count} match(es) with {count * 4} headless clients.", flush=True)
            try:
                start_clients(client, count, scenario, players)
                summary = collect(root, scenario / "server.csv", name, args.seconds, args.interval,
                                  workload_checker(players, count), timeout=args.timeout, expected_rooms=count)
                summaries.append({"matches": count, "clients": count * 4, **summary})
            finally:
                stop_processes([player[0] for player in players.values()])
            wait_for_rooms_to_exit(root)
    finally:
        stop_processes([gateway])

    output = directory / "comparison.json"
    output.write_text(json.dumps(summaries, indent=2) + "\n")
    print(f"Comparison: {output}")
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    launcher = commands.add_parser("serve", help="Run the local loopback matchmaker until Ctrl+C")
    launcher.add_argument("--server", type=Path, default=SERVER_BUILD)
    launcher.add_argument("--max-rooms", type=int, default=16)
    launcher.add_argument("--first-room-port", type=int, default=20000)
    measurement = commands.add_parser("sample", help="Write interval CPU and RSS measurements and a summary")
    measurement.add_argument("scenario", help="Scenario label, e.g. idle or two-matches")
    measurement.add_argument("--seconds", type=float, default=120)
    measurement.add_argument("--interval", type=float, default=2)
    measurement.add_argument("--pid", type=int)
    sweep = commands.add_parser("stress", help="Launch headless clients and benchmark 1–4 concurrent matches")
    sweep.add_argument("--server", type=Path, default=SERVER_BUILD)
    sweep.add_argument("--client", type=Path, default=CLIENT_BUILD)
    sweep.add_argument("--rooms", nargs="+", type=int, choices=range(1, 5), default=[1, 2, 3, 4])
    sweep.add_argument("--seconds", type=float, default=15, help="Seconds of simultaneous combat per scenario")
    sweep.add_argument("--interval", type=float, default=1)
    sweep.add_argument("--timeout", type=float, default=180, help="Maximum wall-clock seconds per scenario")
    args = parser.parse_args()
    OUTPUT.mkdir(parents=True, exist_ok=True)
    if args.command == "serve":
        return serve(args)
    if args.command == "sample" and (not args.scenario or not all(c.isalnum() or c in "-_" for c in args.scenario)):
        parser.error("Use letters, numbers, hyphens and underscores in the scenario label.")
    if not math.isfinite(args.seconds) or not math.isfinite(args.interval) or args.seconds <= 0 or args.interval < .25:
        parser.error("Use a positive duration and a sample interval of at least 0.25 seconds.")
    if args.command == "stress":
        if not math.isfinite(args.timeout) or args.timeout <= args.seconds:
            parser.error("--timeout must be finite and greater than --seconds.")
        if len(set(args.rooms)) != len(args.rooms):
            parser.error("List each room count only once.")
        return stress(args)
    sample(args)
    return 0


if __name__ == "__main__":
    sys.exit(main())
