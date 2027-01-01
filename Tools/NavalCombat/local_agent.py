"""Controller-side client for a single local fleet. Python 3.10+, standard library only."""
import argparse
import json
import re
from pathlib import Path
from urllib import error, request


class _NoRedirect(request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


class LocalAgent:
    def __init__(self, connection):
        config = json.loads(Path(connection).read_text(encoding="utf-8-sig"))
        self.url = config["baseUrl"]
        if not re.fullmatch(r"http://127\.0\.0\.1:\d+/api/v1/agent", self.url):
            raise ValueError("Expected a local game URL")
        self._token = config["token"]
        self._client = request.build_opener(request.ProxyHandler({}), _NoRedirect())

    def call(self, route, body=None):
        data = json.dumps(body, allow_nan=False).encode() if body is not None else None
        req = request.Request(self.url + "/" + route, data, {
            "Authorization": "Bearer " + self._token, "Content-Type": "application/json"})
        try:
            with self._client.open(req, timeout=35) as reply:
                return None if reply.status == 204 else json.load(reply)
        except error.HTTPError as exc:
            with exc:
                raise RuntimeError(f"{route} HTTP {exc.code}: {exc.read(256).decode(errors='replace')}") from None

    def wait(self):
        """Return the next open planning window, or the final situation."""
        while True:
            view = self.call("wait-for-turn")
            if view is not None:
                return view

    def snapshot(self):
        """Wait, then fetch a consistent view including the last two-minute report."""
        self.wait()
        return self.call("snapshot")

    def play(self, snapshot, intent, orders=(), formation=None, log=None):
        """Validate and apply a plan, then commit once. Never retry a write automatically."""
        view = snapshot["situation"]
        if not view["ordersOpen"]:
            raise ValueError("This fleet cannot submit orders now")
        at = view["time"]
        record = dict(snapshot, intent=intent, orders=list(orders), formationOrder=formation)
        if formation is not None:
            body = dict(at=at, formation=formation)
            check = self.call("formation/validate", body)
            if not check["valid"]:
                raise ValueError(check)
            record["formationResult"] = self.call("formation", body)
            if not record["formationResult"]["applied"]:
                raise RuntimeError(record["formationResult"])
        if orders:
            body = dict(at=at, orders=record["orders"])
            check = self.call("orders/validate", body)
            if any(not r["valid"] for r in check):
                raise ValueError(check)
            record["results"] = self.call("orders", body)
            if any(not r["applied"] for r in record["results"]):
                raise RuntimeError(record["results"])
        record["commit"] = self.call("end-turn", dict(at=at))
        if log is not None:
            with Path(log).open("a", encoding="utf-8") as f:
                f.write(json.dumps(record, ensure_ascii=False, allow_nan=False) + "\n")
        return record


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("connection", type=Path, help="Private connection JSON file")
    parser.add_argument("route", help="GET route, or POST route with --body")
    parser.add_argument("--body", type=Path, help="Read a JSON request body from this file")
    args = parser.parse_args()
    payload = json.loads(args.body.read_text(encoding="utf-8-sig")) if args.body else None
    print(json.dumps(LocalAgent(args.connection).call(args.route, payload), indent=2))
