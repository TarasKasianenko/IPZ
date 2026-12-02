import argparse
import glob
import json
import math
import re
import socket
import sys
import threading
import time
import urllib.request
from pathlib import Path

sys.modules["sounddevice"] = None

import cv2
import mediapipe as mp
from mediapipe.tasks.python import BaseOptions
from mediapipe.tasks.python import vision

try:
    import numpy as np
    import pyrealsense2 as rs
except ImportError:
    rs = None

MODEL_URL = "https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/latest/hand_landmarker.task"
MODEL_PATH = Path(__file__).with_name("hand_landmarker.task")
CONFIG_PATH = Path(__file__).with_name("cameras.json")
PLAYERS = 2
HANDS_PER_PLAYER = 2
SIDES = ("Left", "Right")
THUMBNAIL_WIDTH = 240
THUMBNAIL_EVERY = 2
THUMBNAIL_MAX_BYTES = 60000
CAMERA_BACKENDS = {
    "win32": ("CAP_DSHOW", "CAP_MSMF"),
    "linux": ("CAP_V4L2",),
    "darwin": ("CAP_AVFOUNDATION",),
}
PROBE_RANGE = 6
CAPTURE_SIZE = (640, 480)
CAPTURE_FPS = 30
NON_COLOUR_FORMATS = {"Z16 ", "GREY", "Y8  ", "Y8I ", "Y12I", "Y16 "}
STALE_AFTER = 1.0
OPEN_ATTEMPTS = 5
REALSENSE_BASE = 100
REALSENSE_MODES = ((640, 480, 60), (640, 480, 30), (640, 480, 15), (0, 0, 0))
REALSENSE_TIMEOUT_MS = 1000
DEPTH_RANGE = (0.15, 3.0)
DEPTH_WINDOW = 4
DEPTH_MIN_SAMPLES = 6
DEPTH_PERCENTILE = 30
INDEX_TIP = 8
DEPTH_LANDMARKS = (5, 6, 7, 8, 9)
PALM_LANDMARKS = (0, 5, 9, 13, 17)
TRACK_MEMORY = 0.4
TRACK_MAX_JUMP = 0.35
DUPLICATE_DISTANCE = 0.25
SHARED_MARGIN = 0.08


def ensure_model():
    if not MODEL_PATH.exists():
        print(f"Downloading {MODEL_URL}")
        urllib.request.urlretrieve(MODEL_URL, MODEL_PATH)
    return str(MODEL_PATH)


def realsense_serials():
    if rs is None:
        return []
    try:
        devices = rs.context().query_devices()
        return sorted(d.get_info(rs.camera_info.serial_number) for d in devices
                      if any(s.is_color_sensor() for s in d.query_sensors()))
    except RuntimeError:
        return []


class RealSenseCapture:
    def __init__(self, serial):
        self.pipeline = None
        self.align = None
        self.depth_scale = 0.0
        self.depth = None
        for width, height, fps in REALSENSE_MODES:
            for with_depth in (True, False):
                config = rs.config()
                config.enable_device(serial)
                config.enable_stream(rs.stream.color, width, height, rs.format.bgr8, fps)
                if with_depth:
                    config.enable_stream(rs.stream.depth, width, height, rs.format.z16, fps)
                pipeline = rs.pipeline()
                try:
                    profile = pipeline.start(config)
                except RuntimeError:
                    continue
                self.pipeline = pipeline
                if with_depth:
                    self.align = rs.align(rs.stream.color)
                    self.depth_scale = profile.get_device().first_depth_sensor().get_depth_scale()
                if fps >= 60:
                    self._keep_frame_rate(pipeline)
                print(f"RealSense {serial}: colour {width}x{height}@{fps}, depth {'on' if with_depth else 'off'}", flush=True)
                return

    @staticmethod
    def _keep_frame_rate(pipeline):
        for sensor in pipeline.get_active_profile().get_device().query_sensors():
            if sensor.is_color_sensor() and sensor.supports(rs.option.auto_exposure_priority):
                try:
                    sensor.set_option(rs.option.auto_exposure_priority, 0)
                except RuntimeError:
                    pass

    def isOpened(self):
        return self.pipeline is not None

    def read(self):
        if self.pipeline is None:
            return False, None
        try:
            ok, frames = self.pipeline.try_wait_for_frames(REALSENSE_TIMEOUT_MS)
            if ok and self.align is not None:
                frames = self.align.process(frames)
        except RuntimeError:
            return False, None
        colour = frames.get_color_frame() if ok else None
        if not colour:
            return False, None
        depth = frames.get_depth_frame() if self.align is not None else None
        self.depth = np.asanyarray(depth.get_data()).astype(np.float32) * self.depth_scale if depth else None
        return True, np.asanyarray(colour.get_data()).copy()

    def release(self):
        if self.pipeline is not None:
            try:
                self.pipeline.stop()
            except RuntimeError:
                pass
            self.pipeline = None


def open_realsense(index):
    serials = realsense_serials()
    position = index - REALSENSE_BASE
    if not 0 <= position < len(serials):
        return None
    cap = RealSenseCapture(serials[position])
    return cap if cap.isOpened() else None


def try_open_camera(index, strict=False):
    if index >= REALSENSE_BASE:
        return open_realsense(index)
    names = CAMERA_BACKENDS.get(sys.platform, ())
    backends = [getattr(cv2, name) for name in names]
    if not strict or not backends:
        backends.append(cv2.CAP_ANY)
    for backend in backends:
        for sized in (True, False):
            cap = cv2.VideoCapture(index, backend)
            if not cap.isOpened():
                cap.release()
                break
            if sized:
                cap.set(cv2.CAP_PROP_FRAME_WIDTH, CAPTURE_SIZE[0])
                cap.set(cv2.CAP_PROP_FRAME_HEIGHT, CAPTURE_SIZE[1])
                cap.set(cv2.CAP_PROP_FPS, CAPTURE_FPS)
            if any(cap.read()[0] for _ in range(OPEN_ATTEMPTS)):
                return cap
            cap.release()
    return None


def fourcc(cap):
    if isinstance(cap, RealSenseCapture):
        return "BGR3"
    return int(cap.get(cv2.CAP_PROP_FOURCC)).to_bytes(4, "little").decode("ascii", "replace")


class Grabber:
    def __init__(self, cap):
        self.cap = cap
        self.latest = None
        self.depth = None
        self.fresh = threading.Event()
        self.running = True
        threading.Thread(target=self._run, daemon=True).start()

    def _run(self):
        try:
            while self.running:
                ok, frame = self.cap.read()
                if not ok:
                    time.sleep(0.05)
                    continue
                self.latest = (frame, getattr(self.cap, "depth", None), time.monotonic())
                self.fresh.set()
        finally:
            self.cap.release()

    def get(self, wait=0.0):
        if wait > 0:
            if not self.fresh.wait(wait):
                return None
            self.fresh.clear()
        latest = self.latest
        if latest is None or time.monotonic() - latest[2] > STALE_AFTER:
            self.depth = None
            return None
        self.depth = latest[1]
        return latest[0]

    def release(self):
        self.running = False


def open_camera(index):
    cap = try_open_camera(index)
    if cap is not None and fourcc(cap) in NON_COLOUR_FORMATS:
        cap.release()
        cap = None
    if cap is None:
        for other in candidate_indexes():
            if other == index or (cap := try_open_camera(other, strict=True)) is None:
                continue
            if fourcc(cap) in NON_COLOUR_FORMATS:
                cap.release()
                continue
            print(f"Camera {index} gives no frames, using camera {other}", flush=True)
            return Grabber(cap), other
        raise SystemExit(f"Cannot open camera {index}. Is it in use, or blocked in the system privacy settings?")
    return Grabber(cap), index


def is_realsense_node(index):
    try:
        return "RealSense" in Path(f"/sys/class/video4linux/video{index}/name").read_text()
    except OSError:
        return False


def candidate_indexes():
    serials = realsense_serials()
    extra = [REALSENSE_BASE + i for i in range(len(serials))]
    if sys.platform == "linux":
        found = sorted(int(m.group(1)) for p in glob.glob("/dev/video*") if (m := re.fullmatch(r"/dev/video(\d+)", p)))
        if serials:
            found = [i for i in found if not is_realsense_node(i)]
        if found or extra:
            return found + extra
    return list(range(PROBE_RANGE)) + extra


def load_config():
    try:
        data = json.loads(CONFIG_PATH.read_text())
        return int(data.get("p1", 0)), int(data.get("p2", -1))
    except (OSError, ValueError, TypeError):
        return 0, -1


def save_config(p1, p2):
    try:
        CONFIG_PATH.write_text(json.dumps({"p1": p1, "p2": p2}))
    except OSError as e:
        print(f"Cannot save {CONFIG_PATH.name}: {e}", flush=True)


class Cameras:
    def __init__(self, p1, p2):
        self.lock = threading.Lock()
        self.p2 = -1
        self.p1_cap, self.p1 = open_camera(p1)
        self.p2_cap = None
        self.available = [self.p1]
        self.error = ""
        self.pending = None
        self.scanning = False
        if p2 >= 0 and p2 != self.p1:
            self.switch_p2(p2)

    def request(self, p1, p2):
        with self.lock:
            self.pending = (p1, p2)

    def apply_pending(self):
        with self.lock:
            pending, self.pending = self.pending, None
        if pending is None:
            return
        p1, p2 = pending
        self.error = ""
        if p1 is not None and p1 != self.p1:
            self.switch_p1(p1)
        if p2 is not None and p2 != self.p2:
            self.switch_p2(p2)
        save_config(self.p1, self.p2)

    def switch_p1(self, index):
        if index < 0:
            return
        if index == self.p2:
            self.close_p2()
        cap = try_open_camera(index)
        if cap is None:
            self.error = f"Nie można otworzyć kamery {index}"
            return
        self.p1_cap.release()
        self.p1_cap, self.p1 = Grabber(cap), index

    def switch_p2(self, index):
        self.close_p2()
        if index < 0 or index == self.p1:
            return
        cap = try_open_camera(index)
        if cap is None:
            self.error = f"Nie można otworzyć kamery {index}"
            return
        self.p2_cap, self.p2 = Grabber(cap), index

    def close_p2(self):
        if self.p2_cap is not None:
            self.p2_cap.release()
        self.p2_cap, self.p2 = None, -1

    def scan(self):
        with self.lock:
            if self.scanning:
                return
            self.scanning = True
        threading.Thread(target=self._scan, daemon=True).start()

    def _scan(self):
        found = []
        for index in candidate_indexes():
            if index in (self.p1, self.p2):
                found.append(index)
                continue
            cap = try_open_camera(index, strict=True)
            if cap is None:
                continue
            ok = fourcc(cap) not in NON_COLOUR_FORMATS and cap.read()[0]
            cap.release()
            if ok:
                found.append(index)
        with self.lock:
            self.available = sorted(set(found) | {self.p1} | ({self.p2} if self.p2 >= 0 else set()))
            self.scanning = False
        print(f"Cameras found: {self.available}", flush=True)

    def state(self):
        with self.lock:
            return {"p1": self.p1, "p2": self.p2, "available": list(self.available),
                    "scanning": self.scanning, "error": self.error}

    def release(self):
        self.p1_cap.release()
        self.close_p2()


def listen_for_commands(sock, cameras):
    while True:
        try:
            data, _ = sock.recvfrom(4096)
            command = json.loads(data.decode())
        except OSError:
            return
        except ValueError:
            continue
        if command.get("scan"):
            cameras.scan()
        if "p1" in command or "p2" in command:
            p1 = command.get("p1")
            p2 = command.get("p2")
            cameras.request(None if p1 is None else int(p1), None if p2 is None else int(p2))


def hand_label(name, mirrored):
    if mirrored:
        return name
    return {"Left": "Right", "Right": "Left"}.get(name, name)


class Hand:
    def __init__(self, lms, label, score, aspect):
        self.lms = lms
        self.label = label
        self.score = score
        self.aspect = aspect
        self.x = sum(lms[i].x for i in PALM_LANDMARKS) / len(PALM_LANDMARKS)
        y = sum(lms[i].y for i in PALM_LANDMARKS) / len(PALM_LANDMARKS)
        self.centre = (self.x * aspect, y)
        self.size = math.hypot((lms[0].x - lms[9].x) * aspect, lms[0].y - lms[9].y)


def landmark_gap(first, second):
    return sum(math.hypot((a.x - b.x) * first.aspect, a.y - b.y) for a, b in zip(first.lms, second.lms)) / len(first.lms)


def detected_hands(result, mirrored, aspect):
    hands = [Hand(lms, hand_label(cats[0].category_name, mirrored), cats[0].score, aspect)
             for lms, cats in zip(result.hand_landmarks, result.handedness)]
    kept = []
    for hand in sorted(hands, key=lambda h: -h.score):
        if all(landmark_gap(hand, other) > DUPLICATE_DISTANCE * max(hand.size, other.size) for other in kept):
            kept.append(hand)
    return kept


class SlotTracker:
    def __init__(self):
        self.last = [None] * (PLAYERS * HANDS_PER_PLAYER)

    def _recent(self, slot, now):
        return self.last[slot] is not None and now - self.last[slot][1] <= TRACK_MEMORY

    def assign(self, hands, players_of, home_of, now, slots, keep_any=False):
        allowed = [players_of(hand) for hand in hands]
        pairs = []
        for i, hand in enumerate(hands):
            for slot in range(len(slots)):
                if (not keep_any and slot // HANDS_PER_PLAYER not in allowed[i]) or not self._recent(slot, now):
                    continue
                distance = math.dist(hand.centre, self.last[slot][0])
                if distance <= TRACK_MAX_JUMP:
                    pairs.append((distance, i, slot))

        placed = {}
        for _, i, slot in sorted(pairs):
            if i not in placed and slot not in placed.values():
                placed[i] = slot

        for i in sorted(set(range(len(hands))) - set(placed), key=lambda k: hands[k].x):
            free = [slot for slot in range(len(slots))
                    if slot // HANDS_PER_PLAYER in allowed[i] and slot not in placed.values()]
            if not free:
                continue
            placed[i] = min(free, key=lambda slot: (slot // HANDS_PER_PLAYER != home_of(hands[i]),
                                                    self._recent(slot, now),
                                                    SIDES[slot % HANDS_PER_PLAYER] != hands[i].label))

        for i, slot in placed.items():
            slots[slot] = hands[i].lms
            self.last[slot] = (hands[i].centre, now)
        return slots


def shared_home(hand):
    return min(int(hand.x * PLAYERS), PLAYERS - 1)


def shared_players(hand):
    if abs(hand.x - 0.5) < SHARED_MARGIN:
        return set(range(PLAYERS))
    return {shared_home(hand)}


def assign_shared(tracker, result, mirrored, aspect, now):
    slots = [None] * (PLAYERS * HANDS_PER_PLAYER)
    return tracker.assign(detected_hands(result, mirrored, aspect), shared_players, shared_home, now, slots, keep_any=True)


def assign_separate(tracker, results, mirrored, aspects, now):
    slots = [None] * (PLAYERS * HANDS_PER_PLAYER)
    for player, (result, aspect) in enumerate(zip(results, aspects)):
        if result is not None:
            tracker.assign(detected_hands(result, mirrored, aspect),
                           lambda hand, p=player: {p}, lambda hand, p=player: p, now, slots)
    return slots


def sample_depth(depth, lm):
    h, w = depth.shape[:2]
    x = min(max(int(lm.x * w), 0), w - 1)
    y = min(max(int(lm.y * h), 0), h - 1)
    window = depth[max(y - DEPTH_WINDOW, 0):y + DEPTH_WINDOW + 1, max(x - DEPTH_WINDOW, 0):x + DEPTH_WINDOW + 1]
    valid = window[(window > DEPTH_RANGE[0]) & (window < DEPTH_RANGE[1])]
    return float(np.percentile(valid, DEPTH_PERCENTILE)) if valid.size >= DEPTH_MIN_SAMPLES else 0.0


def hand_depth(lms, depth):
    if lms is None or depth is None:
        return 0.0
    samples = [d for d in (sample_depth(depth, lms[i]) for i in DEPTH_LANDMARKS) if d > 0]
    return float(np.median(samples)) if samples else 0.0


def build_packet(slots, depths, timestamp_ms, cameras):
    hands = []
    for i, lms in enumerate(slots):
        points = []
        if lms is not None:
            for lm in lms:
                points.extend((round(lm.x, 4), round(lm.y, 4), round(lm.z, 4)))
        hands.append({
            "player": i // HANDS_PER_PLAYER,
            "side": SIDES[i % HANDS_PER_PLAYER],
            "present": lms is not None,
            "points": points,
            "depth": round(depths[i], 3),
        })
    return {"t": timestamp_ms, "hands": hands, "cameras": cameras}


def draw_skeleton(frame, lms, color):
    h, w = frame.shape[:2]
    pts = [(int(lm.x * w), int(lm.y * h)) for lm in lms]
    for c in vision.HandLandmarksConnections.HAND_CONNECTIONS:
        cv2.line(frame, pts[c.start], pts[c.end], (255, 255, 255), 2)
    for p in pts:
        cv2.circle(frame, p, 4, color, -1)
    return pts


PLAYER_COLORS = [(62, 129, 0), (214, 98, 29)]


def draw_hands(frame, slots, depths, players):
    for i, lms in enumerate(slots):
        player = i // HANDS_PER_PLAYER
        if lms is None or player not in players:
            continue
        pts = draw_skeleton(frame, lms, PLAYER_COLORS[player])
        cv2.putText(frame, f"P{player + 1} {SIDES[i % HANDS_PER_PLAYER]}", (pts[0][0], pts[0][1] + 24),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.7, PLAYER_COLORS[player], 2)
        if depths[i] > 0:
            cv2.putText(frame, f"{depths[i]:.2f} m", (pts[INDEX_TIP][0] + 10, pts[INDEX_TIP][1] - 10),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.6, (255, 255, 255), 2)


def draw_divider(frame):
    h, w = frame.shape[:2]
    for k in range(1, PLAYERS):
        cv2.line(frame, (w * k // PLAYERS, 0), (w * k // PLAYERS, h), (200, 200, 200), 1)


def centre_strip(frame, width_share):
    h, w = frame.shape[:2]
    strip = int(w * width_share)
    left = (w - strip) // 2
    return frame[:, left:left + strip]


def side_by_side(first, second):
    h = first.shape[0]
    if second.shape[0] != h:
        second = cv2.resize(second, (second.shape[1] * h // second.shape[0], h))
    joined = cv2.hconcat([centre_strip(first, 0.5), centre_strip(second, 0.5 * first.shape[1] / second.shape[1])])
    draw_divider(joined)
    return joined


def send_thumbnail(sock, frame, target):
    h, w = frame.shape[:2]
    small = cv2.resize(frame, (THUMBNAIL_WIDTH, THUMBNAIL_WIDTH * h // w))
    ok, jpeg = cv2.imencode(".jpg", small, [cv2.IMWRITE_JPEG_QUALITY, 55])
    if ok and jpeg.size <= THUMBNAIL_MAX_BYTES:
        sock.sendto(jpeg.tobytes(), target)


def frame_aspect(frame):
    h, w = frame.shape[:2]
    return w / h


def to_image(frame):
    return mp.Image(image_format=mp.ImageFormat.SRGB, data=cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))


def main():
    parser = argparse.ArgumentParser(description="MediaPipe hand tracker -> Unity over UDP")
    parser.add_argument("--camera", type=int, default=None, help="player 1 camera, default from cameras.json or 0")
    parser.add_argument("--camera-p2", type=int, default=None, help="player 2 camera, -1 to share player 1's camera")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=5052)
    parser.add_argument("--show", action="store_true", help="show camera preview window")
    parser.add_argument("--hide", action="store_true", help="no preview window, overrides --show")
    parser.add_argument("--no-mirror", action="store_true")
    args = parser.parse_args()
    if args.hide:
        args.show = False

    saved_p1, saved_p2 = load_config()
    p1 = saved_p1 if args.camera is None else args.camera
    p2 = saved_p2 if args.camera_p2 is None else args.camera_p2
    model = ensure_model()
    mirrored = not args.no_mirror

    def make_landmarker(hands):
        return vision.HandLandmarker.create_from_options(vision.HandLandmarkerOptions(
            base_options=BaseOptions(model_asset_path=model),
            running_mode=vision.RunningMode.IMAGE,
            num_hands=hands,
        ))

    def read(grabber, wait=0.0):
        frame = grabber.get(wait)
        if frame is None:
            return None, None
        depth = grabber.depth
        if mirrored:
            return cv2.flip(frame, 1), None if depth is None else depth[:, ::-1]
        return frame.copy(), depth

    cameras = Cameras(p1, p2)
    cameras.scan()

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    target = (args.host, args.port)
    game_preview = (args.host, args.port + 1)
    player_previews = [(args.host, args.port + 2), (args.host, args.port + 3)]
    control = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    control.bind((args.host, args.port + 4))
    threading.Thread(target=listen_for_commands, args=(control, cameras), daemon=True).start()

    frame_index = 0
    tracker = SlotTracker()
    start = time.monotonic()
    print(f"Sending to udp://{args.host}:{args.port}, commands on {args.port + 4}, Ctrl+C to stop", flush=True)

    with make_landmarker(PLAYERS * HANDS_PER_PLAYER) as first_landmarker, \
            make_landmarker(HANDS_PER_PLAYER) as second_landmarker:
        try:
            while True:
                cameras.apply_pending()
                first, first_depth = read(cameras.p1_cap, wait=1.0)
                if first is None:
                    continue
                timestamp_ms = int((time.monotonic() - start) * 1000)
                first_result = first_landmarker.detect(to_image(first))

                second, second_depth = read(cameras.p2_cap) if cameras.p2_cap is not None else (None, None)
                if second is None:
                    slots = assign_shared(tracker, first_result, mirrored, frame_aspect(first), time.monotonic())
                    depths = [hand_depth(lms, first_depth) for lms in slots]
                else:
                    second_result = second_landmarker.detect(to_image(second))
                    slots = assign_separate(tracker, [first_result, second_result], mirrored,
                                            [frame_aspect(first), frame_aspect(second)], time.monotonic())
                    depths = [hand_depth(lms, first_depth if i // HANDS_PER_PLAYER == 0 else second_depth)
                              for i, lms in enumerate(slots)]

                packet = build_packet(slots, depths, timestamp_ms, cameras.state())
                sock.sendto(json.dumps(packet).encode(), target)

                if second is None:
                    draw_hands(first, slots, depths, (0, 1))
                    draw_divider(first)
                    combined = first
                else:
                    draw_hands(first, slots, depths, (0,))
                    draw_hands(second, slots, depths, (1,))
                    combined = side_by_side(first, second)

                if frame_index % THUMBNAIL_EVERY == 0:
                    send_thumbnail(sock, combined, game_preview)
                    send_thumbnail(sock, first, player_previews[0])
                    if second is not None:
                        send_thumbnail(sock, second, player_previews[1])
                frame_index += 1

                if args.show:
                    cv2.imshow("IPZ tracker", combined)
                    if cv2.waitKey(1) & 0xFF in (27, ord("q")):
                        break
        except KeyboardInterrupt:
            pass
    control.close()
    cameras.release()
    cv2.destroyAllWindows()


if __name__ == "__main__":
    main()
