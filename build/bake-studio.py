"""Bake the Gallery's analytic studio and brushed paint. Python 3, no dependencies."""
from math import cos, sin, tau, sqrt
from pathlib import Path
from struct import pack
from zlib import compress, crc32

out = Path(__file__).resolve().parents[1] / "samples/TedToolkit.Hexa.UI.Gallery/Studio"
out.mkdir(exist_ok=True)
samples = 128
sequence = [(i / samples, int(f"{i:016b}"[::-1], 2) / 65536) for i in range(samples)]


def png(name, size, pixel):
    def chunk(tag, data):
        return pack(">I", len(data)) + tag + data + pack(">I", crc32(tag + data))
    raw = bytearray()
    for y in range(size):
        raw.append(0)
        for x in range(size):
            for channel in pixel((x + 0.5) / size, (y + 0.5) / size):
                raw.append(max(0, min(255, round(255 * channel))))
    data = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
    (out / name).write_bytes(data + chunk(b"IDAT", compress(raw, 9)) + chunk(b"IEND", b""))


def ggx(rough):
    a2 = rough ** 4
    for u, v in sequence:
        z = sqrt((1 - v) / (1 + (a2 - 1) * v))
        r = sqrt(max(0, 1 - z*z))
        yield r*cos(tau*u), r*sin(tau*u), z


def brdf(nv, rough):
    vx = sqrt(1 - nv*nv)
    a = b = 0
    a2 = rough ** 4
    for x, _, nh in ggx(rough):
        vh = max(0, vx*x + nv*nh)
        nl = 2*vh*nh - nv
        if nl > 0:
            g = 2*nl*vh / (nh*(nl*sqrt(nv*nv*(1-a2)+a2) + nv*sqrt(nl*nl*(1-a2)+a2)))
            f = (1-vh)**5
            a += (1-f)*g
            b += f*g
    return a/samples, b/samples, 0, 1


def unit(v):
    length = sqrt(sum(c*c for c in v))
    return tuple(c/length for c in v)


def rays(rough):
    if rough is None:
        for u, v in sequence:
            yield sqrt(v)*cos(tau*u), sqrt(v)*sin(tau*u), sqrt(1-v), 1
    elif rough == 0:
        yield 0, 0, 1, 1
    else:
        for x, y, z in ggx(rough):
            nl = 2*z*z-1
            if nl > 0:
                yield 2*x*z, 2*y*z, nl, nl


def integrate(n, kernel):
    nx, ny, nz = n
    tx, ty, tz = unit((nz, 0, -nx) if abs(ny) < .999 else (0, nz, -ny))
    bx, by, bz = ny*tz-nz*ty, nz*tx-nx*tz, nx*ty-ny*tx
    r = g = b = total = 0
    for u, v, w, weight in kernel:
        x, y, z = tx*u+bx*v+nx*w, ty*u+by*v+ny*w, tz*u+bz*v+nz*w
        sky = .10 + .28*max(0, y) + .65*max(0, 1-abs(y-.1)*4)
        warm = 5.0 if -.68 < x < -.36 and y > .02 else 0
        cool = 3.0 if .40 < z < .55 and y > -.18 else 0
        r += weight*(sky*.75 + warm + cool*.65)
        g += weight*(sky*.87 + warm*.92 + cool*.86)
        b += weight*(sky + warm*.80 + cool)
        total += weight
    return pack("<4e", r/total, g/total, b/total, 1)


def cube(name, side, levels):
    with (out / name).open("wb") as stream:
        stream.write(b"\xabKTX 11\xbb\r\n\x1a\n")
        stream.write(pack("<13I", 0x04030201, 0x140b, 2, 0x1908, 0x881a, 0x1908,
                          side, side, 0, 0, 6, levels, 0))
        for level in range(levels):
            kernel = list(rays(level/(levels-1) if levels > 1 else None))
            stream.write(pack("<I", side*side*8))
            for face in range(6):
                for y in range(side):
                    for x in range(side):
                        u, v = (2*x+1)/side-1, (2*y+1)/side-1
                        direction = ((1,-v,-u), (-1,-v,u), (u,1,v), (u,-1,-v), (u,-v,1), (-u,-v,-1))[face]
                        stream.write(integrate(unit(direction), kernel))
            side //= 2


def brush(u, v):
    return sin(tau * (19*v + .18*sin(tau*u))) * .5 + .5


cube("diffuse.ktx", 16, 1)
cube("specular.ktx", 64, 7)
png("brdf.png", 64, brdf)
png("paint.png", 128, lambda u, v: (.86+.11*brush(u,v), .92+.08*brush(u,v), 1, 1))
png("normal.png", 128, lambda u, v: (.5, .485+.03*brush(u,v), 1, 1))
png("orm.png", 128, lambda u, v: (1, .72+.28*brush(u,v), 1, 1))
