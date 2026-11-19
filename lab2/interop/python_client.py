#!/usr/bin/env python3
"""
Python Raw TCP Socket Client for Coffee Shop Server (Bonus requirement)
Uses only Python standard library 'socket' and 'json'.
Demonstrates multi-language interoperability over raw TCP sockets.
"""

import socket
import json
import sys
import time

def main():
    host = sys.argv[1] if len(sys.argv) > 1 else "127.0.0.1"
    port = int(sys.argv[2]) if len(sys.argv) > 2 else 5050

    print(f"[Python Client] Connecting to Coffee Shop Server at {host}:{port} via raw TCP socket...")
    s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    try:
        s.connect((host, port))
        print("[Python Client] Connected successfully!")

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

        # 1. Request Menu
        print("\n[Python Client] Requesting menu...")
        send_msg("MENU_REQ")
        menu_res = recv_msg()
        print(f"[Python Client] Received Menu Response: {json.dumps(menu_res, indent=2)}")

        # 2. Place Order (1 Coffee, 1 Croissant = 6s prep)
        print("\n[Python Client] Ordering 1 coffee and 1 croissant...")
        order_payload = {"items": {"coffee": 1, "croissant": 1}}
        send_msg("ORDER_REQ", order_payload)
        order_res = recv_msg()
        print(f"[Python Client] Received Order Response: {json.dumps(order_res, indent=2)}")

        if order_res and order_res.get("p", {}).get("success"):
            order_id = order_res["p"]["orderId"]
            prep_time = order_res["p"]["preparationTime"]
            print(f"[Python Client] Order #{order_id} accepted! Waiting {prep_time}s for preparation...")

            ready_msg = recv_msg()
            print(f"[Python Client] 🔔 ORDER READY NOTIFICATION: {json.dumps(ready_msg, indent=2)}")

        print("\n[Python Client] Python client execution finished successfully!")

    finally:
        s.close()

if __name__ == "__main__":
    main()

