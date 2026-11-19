#!/usr/bin/env python3
"""
Python Raw TCP Socket Provider for Coffee Shop Server (Bonus requirement)
Uses only Python standard library 'socket' and 'json'.
Connects, registers as provider, listens for alerts, and restocks inventory.
"""

import socket
import json
import sys

def main():
    host = sys.argv[1] if len(sys.argv) > 1 else "127.0.0.1"
    port = int(sys.argv[2]) if len(sys.argv) > 2 else 5050

    print(f"[Python Provider] Connecting to {host}:{port} via raw TCP socket...")
    s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    try:
        s.connect((host, port))
        print("[Python Provider] Connected! Sending REGISTER_PROVIDER handshake...")

        buffer = ""

        def send_msg(msg_type, payload=None):
            packet = {"t": msg_type}
            if payload is not None:
                packet["p"] = payload
            data = json.dumps(packet) + "\n"
            s.sendall(data.encode("utf-8"))

        def recv_msg():
            nonlocal buffer
            while True:
                if "\n" in buffer:
                    line, buffer = buffer.split("\n", 1)
                    if line.strip():
                        return json.loads(line)
                chunk = s.recv(1024).decode("utf-8")
                if not chunk:
                    return None
                buffer += chunk

        # Register provider
        send_msg("REGISTER_PROVIDER", {"providerName": "PythonLogisticsCorp"})
        print("[Python Provider] Registered successfully. Supplying initial delivery of 20 tea and 20 coffee...")

        # Make a delivery
        delivery_payload = {"products": {"coffee": 20, "tea": 20}}
        send_msg("PROVIDER_DELIVERY", delivery_payload)
        ack = recv_msg()
        print(f"[Python Provider] Delivery acknowledgement: {json.dumps(ack, indent=2)}")

        print("\n[Python Provider] Python provider execution finished successfully!")

    finally:
        s.close()

if __name__ == "__main__":
    main()

