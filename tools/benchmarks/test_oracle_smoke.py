"""Independent of historical folders and Rhino. Run next to gray_scott_oracle.py."""
import gray_scott_oracle as rd


def check(ok, label):
    if not ok:
        raise RuntimeError(label)


def reject(call):
    try:
        call()
    except (ValueError, FileExistsError):
        return
    raise RuntimeError("Bad input accepted")


def run():
    rd.self_check()
    check(len(list(rd.scenarios())) == 13, "case count")
    for periodic, edge in ((False, 0), (True, .02)):
        frames = rd.predict("corner", 23, 13, 1, periodic)
        check(abs(frames[1]["B"][22 * 13] - edge) < 1e-14, "boundary")
    check(abs(rd.solve(rd.state(23, 13))[-1][-1][0] - .64875) < 1e-14, "expansion")
    frames = rd.predict("uniform-base", 23, 13, 1, False)
    check(rd.compare(frames, frames)["error"] == 0, "identity")
    for bad in (float("nan"), -1, True, .95):
        raw = rd.predict("uniform-base", 23, 13, 1, False)
        raw[-1]["A"][1] = bad
        reject(lambda: rd.compare(frames, raw))
    reject(lambda: rd.predict("asymmetric", 1, 1, 3, False))
    reject(lambda: rd.compare(frames, frames[:-1]))
    print("CPU reference smoke passed. No host checks performed.")


if __name__ == "__main__":
    run()
