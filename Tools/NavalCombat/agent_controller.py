"""Example naval.turn.v1 controller. Run with Python 3.10+ and select HTTP controller in Fleet seats."""

import argparse
import json
import math
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer


def decide(view):
    """Use only the requesting fleet's observations. Keep the existing course without a contact."""
    if view["protocol"] != "naval.turn.v1":
        raise ValueError("Unsupported protocol")
    friendly = [dict(zip(view["friendlyColumns"].split(","), row, strict=True)) for row in view["friendly"]]
    contacts = [dict(zip(view["contactColumns"].split(","), row, strict=True)) for row in view["contacts"]]
    reply = {"requestId": view["requestId"], "orders": [], "intent": "Maintain current orders."}
    leaders = [ship for ship in friendly if ship["leader"] and ship["control"] == "Independent"
               and ship["state"] == "Operational" and ship["type"] in ("BB", "BC", "CA") and ship["maxKnots"] >= 10]
    if not contacts or not leaders:
        return reply
    lead = leaders[0]

    def offset(contact):
        east = (contact["lon"] - lead["lon"] + 180) % 360 - 180
        return east * math.cos(math.radians(lead["lat"])), contact["lat"] - lead["lat"]

    heavy = [c for c in contacts if c["type"] in ("BB", "BC", "CA")]
    target = min(heavy or contacts, key=lambda c: math.hypot(*offset(c)))
    dx, dy = offset(target)
    bearing = math.degrees(math.atan2(dx, dy))
    distance = math.hypot(dx, dy) * 121500
    if distance > 0.8 * lead["maxGunYd"]:
        course = bearing
        intent = "Close the range"
    else:
        course = min((bearing - 90, bearing + 90),
                     key=lambda angle: abs((angle - lead["heading"] + 180) % 360 - 180))
        intent = "Open broadside arcs"
    reply["orders"].append({"kind": "Course", "shipId": lead["id"], "heading": round(course) % 360,
                            "knots": min(18, math.floor(lead["maxKnots"]))})
    reply["intent"] = f"{intent} with {lead['id']} against {target['id']}."
    return reply


class Controller(BaseHTTPRequestHandler):
    def do_POST(self):
        if self.path != "/turn":
            self.send_error(404)
            return
        try:
            length = int(self.headers.get("Content-Length", "0"))
            if not 0 < length <= 4_194_304:
                self.send_error(413)
                return
            response = json.dumps(decide(json.loads(self.rfile.read(length)))).encode()
        except (ValueError, TypeError, KeyError):
            self.send_error(400)
            return
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(response)))
        self.end_headers()
        self.wfile.write(response)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=8765)
    args = parser.parse_args()
    with ThreadingHTTPServer(("127.0.0.1", args.port), Controller) as server:
        print(f"Listening on http://127.0.0.1:{server.server_port}/turn", flush=True)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass
