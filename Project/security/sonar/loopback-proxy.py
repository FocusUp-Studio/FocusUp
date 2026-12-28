#!/usr/bin/env python3
"""Expose only the fixed private Sonar container to this runner's loopback.

An internal Docker bridge does not publish ports in current Docker engines.
The host may connect to its internal bridge addresses directly. This bounded
TCP relay never accepts a client-selected destination, redirects, or logs data.
"""
import asyncio
import ipaddress
import json
import socket
import subprocess
import sys
from pathlib import Path

CONTAINER = 'focusup-sonar-evaluation'
NETWORK = 'focusup-sonar-isolated'
LISTEN_HOST = '127.0.0.1'
LISTEN_PORT = 19000
TARGET_PORT = 9000
MAX_CONNECTIONS = 48
IDLE_SECONDS = 180


def validate_target(container: dict, network: dict) -> str:
    if network.get('Name') != NETWORK or network.get('Driver') != 'bridge' or network.get('Internal') is not True:
        raise ValueError('Expected the private internal bridge')
    if container.get('Name') != '/' + CONTAINER or container.get('Config', {}).get('User') != '1000:0':
        raise ValueError('Expected non-root evaluation container')
    if not container.get('State', {}).get('Running') or container.get('HostConfig', {}).get('PortBindings'):
        raise ValueError('Container must run without published ports')
    attached = container['NetworkSettings']['Networks']
    if set(attached) != {NETWORK} or attached[NETWORK]['NetworkID'] != network['Id']:
        raise ValueError('Evaluation container must attach to exactly the isolated network')
    ip = ipaddress.IPv4Address(attached[NETWORK]['IPAddress'])
    if not ip.is_private or ip.is_loopback or ip.is_link_local or ip.is_unspecified or ip.is_multicast or ip.is_reserved:
        raise ValueError('Unexpected private evaluation container address')
    subnets = [ipaddress.ip_network(x['Subnet']) for x in network['IPAM']['Config'] if x.get('Subnet')]
    if not any(ip in subnet for subnet in subnets):
        raise ValueError('Destination is outside the verified isolated bridge')
    return str(ip)


def resolve_target() -> str:
    container = json.loads(subprocess.check_output(['docker', 'inspect', CONTAINER], text=True))[0]
    network = json.loads(subprocess.check_output(['docker', 'network', 'inspect', NETWORK], text=True))[0]
    return validate_target(container, network)


async def pump(reader, writer):
    while True:
        data = await asyncio.wait_for(reader.read(65536), IDLE_SECONDS)
        if not data:
            if writer.can_write_eof():
                writer.write_eof()
            return
        writer.write(data)
        await asyncio.wait_for(writer.drain(), IDLE_SECONDS)


def make_handler(target: str, port: int = TARGET_PORT):
    slots = asyncio.Semaphore(MAX_CONNECTIONS)

    async def handle(reader, writer):
        if slots.locked():
            writer.close()
            return
        async with slots:
            upstream = None
            tasks = []
            try:
                remote, upstream = await asyncio.wait_for(asyncio.open_connection(target, port), 5)
                tasks = [asyncio.create_task(pump(reader, upstream)), asyncio.create_task(pump(remote, writer))]
                await asyncio.gather(*tasks)
            except (OSError, TimeoutError, ConnectionError):
                # Startup, timeout or disconnect: return no raw socket or request data.
                pass
            finally:
                for task in tasks:
                    task.cancel()
                if tasks:
                    await asyncio.gather(*tasks, return_exceptions=True)
                for stream in (upstream, writer):
                    if stream is not None:
                        stream.close()
                        try:
                            await asyncio.wait_for(stream.wait_closed(), 2)
                        except (OSError, TimeoutError):
                            pass
    return handle


async def serve(ready: Path):
    target = resolve_target()
    # No public interface, no externally supplied address/port, no Docker port mapping.
    server = await asyncio.start_server(make_handler(target), LISTEN_HOST, LISTEN_PORT,
                                        family=socket.AF_INET, backlog=32)
    print('Sonar loopback relay bound to 127.0.0.1:19000', flush=True)
    ready.write_text('ready\n')
    async with server:
        await server.serve_forever()


if __name__ == '__main__':
    if len(sys.argv) != 2:
        sys.exit('Expected the runner-temporary readiness marker path')
    try:
        asyncio.run(serve(Path(sys.argv[1])))
    except (OSError, ValueError, KeyError, subprocess.SubprocessError):
        sys.exit('Failed to bind the verified private Sonar loopback relay')
