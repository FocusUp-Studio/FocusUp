import asyncio
import importlib.util
from pathlib import Path
import unittest

spec = importlib.util.spec_from_file_location('sonar_proxy', Path(__file__).with_name('loopback-proxy.py'))
proxy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(proxy)


def fixtures():
    network = {'Name': proxy.NETWORK, 'Driver': 'bridge', 'Internal': True, 'Id': 'private-network',
               'IPAM': {'Config': [{'Subnet': '172.29.0.0/24'}]}}
    container = {'Name': '/' + proxy.CONTAINER, 'Config': {'User': '1000:0'}, 'State': {'Running': True},
                 'HostConfig': {'PortBindings': {}}, 'NetworkSettings': {'Networks': {
                     proxy.NETWORK: {'NetworkID': network['Id'], 'IPAddress': '172.29.0.2'}}}}
    return container, network


class ProxyScopeTests(unittest.TestCase):
    def test_only_fixed_internal_nonroot_container(self):
        container, network = fixtures()
        self.assertEqual(proxy.validate_target(container, network), '172.29.0.2')

    def test_reject_external_or_extra_network(self):
        container, network = fixtures()
        network['Internal'] = False
        with self.assertRaises(ValueError):
            proxy.validate_target(container, network)
        network['Internal'] = True
        container['NetworkSettings']['Networks']['bridge'] = {}
        with self.assertRaises(ValueError):
            proxy.validate_target(container, network)

    def test_reject_public_ip_wrong_subnet_root_or_published_port(self):
        for ip in ('8.8.8.8', '172.30.0.2', '127.0.0.1'):
            container, network = fixtures()
            container['NetworkSettings']['Networks'][proxy.NETWORK]['IPAddress'] = ip
            with self.subTest(ip=ip), self.assertRaises(ValueError):
                proxy.validate_target(container, network)
        container, network = fixtures()
        container['HostConfig']['PortBindings'] = {'9000/tcp': [{'HostIp': '0.0.0.0'}]}
        with self.assertRaises(ValueError):
            proxy.validate_target(container, network)
        container, network = fixtures()
        container['Config']['User'] = '0:0'
        with self.assertRaises(ValueError):
            proxy.validate_target(container, network)


class ProxyRelayTests(unittest.IsolatedAsyncioTestCase):
    async def test_bidirectional_tcp_with_half_close(self):
        async def echo(reader, writer):
            data = await reader.read()
            writer.write(b'local:' + data)
            await writer.drain()
            writer.close()
            await writer.wait_closed()

        upstream = await asyncio.start_server(echo, '127.0.0.1', 0)
        upstream_port = upstream.sockets[0].getsockname()[1]
        relay = await asyncio.start_server(proxy.make_handler('127.0.0.1', upstream_port), '127.0.0.1', 0)
        relay_port = relay.sockets[0].getsockname()[1]
        async with upstream, relay:
            reader, writer = await asyncio.open_connection('127.0.0.1', relay_port)
            writer.write(b'synthetic request')
            await writer.drain()
            writer.write_eof()
            self.assertEqual(await asyncio.wait_for(reader.read(), 5), b'local:synthetic request')
            writer.close()
            await writer.wait_closed()
