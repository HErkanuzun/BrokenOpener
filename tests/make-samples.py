# Broken Opener - test ornekleri: duz bir ISO'dan BIN/CUE, MDF/MDS, NRG, CCD, ISZ, karisik ve cok oturumlu CD'ler uretir.
# Kullanim: python make-samples.py <duz.iso> <bos klasor>
import sys, os, struct, zlib, bz2, math, shutil
iso = open(sys.argv[1], 'rb').read(); out = sys.argv[2]
assert len(iso) % 2048 == 0
N = len(iso) // 2048
SYNC = b'\x00' + b'\xff' * 10 + b'\x00'
def w(name, *parts):
    p = os.path.join(out, name); os.makedirs(os.path.dirname(p), exist_ok=True)
    with open(p, 'wb') as f:
        for x in parts: f.write(x)
def bcd(n): return (n // 10) << 4 | n % 10
def hdr(lba, mode):
    a = lba + 150; return SYNC + bytes([bcd(a // 4500), bcd(a // 75 % 60), bcd(a % 75), mode])
def raw1(data, first=0): return b''.join(hdr(first + i, 1) + data[i*2048:i*2048+2048] + bytes(288) for i in range(len(data)//2048))
def raw2(data, first=0): return b''.join(hdr(first + i, 2) + bytes([0,0,8,0]*2) + data[i*2048:i*2048+2048] + bytes(280) for i in range(len(data)//2048))
def sub(raw): return b''.join(raw[i:i+2352] + bytes(96) for i in range(0, len(raw), 2352))
def tone(sec, hz):
    return b''.join(struct.pack('<hh', int(9000*math.sin(2*math.pi*hz*i/44100)), int(9000*math.cos(2*math.pi*hz*i/44100))) for i in range(sec*44100))
def msf(n): return '%02d:%02d:%02d' % (n // 4500, n // 75 % 60, n % 75)
r1 = raw1(iso); a1 = tone(3, 440); a2 = tone(2, 880)

w('binmode1/Oyun.bin', r1); w('binmode1/Oyun.cue', b'FILE "Oyun.bin" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n')
w('binmode2/Oyun.bin', raw2(iso))                                        # CUE yok
w('bin2336/Oyun.bin', b''.join(bytes([0,0,8,0]*2) + iso[i*2048:i*2048+2048] + bytes(280) for i in range(N)))
w('cuerename/Baska Ad.bin', r1); w('cuerename/Oyun.cue', b'FILE "C:\\eski\\yol\\Oyun.bin" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n')
w('cuemissing/Oyun.cue', b'FILE "Oyun.bin" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n')
# karisik CD: veri + iki ses parcasi (ikincinin 2 sn boslugu var)
gap = bytes(2352*150)
w('mixed/Karisik.bin', r1, a1, gap, a2)
c = 'FILE "Karisik.bin" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n  TRACK 02 AUDIO\r\n    TITLE "Açılış"\r\n    INDEX 01 %s\r\n  TRACK 03 AUDIO\r\n    INDEX 00 %s\r\n    INDEX 01 %s\r\n' % (msf(N), msf(N+225), msf(N+375))
w('mixed/Karisik.cue', c.encode('utf-8'))
w('mixednocue/Karisik.bin', r1, a1)
swap = lambda b: b''.join(bytes((b[i+1], b[i])) for i in range(0, len(b), 2))
w('audio/Album.bin', swap(a1), swap(a2)); w('audio/Album.cue', ('PERFORMER "Grup"\r\nFILE "Album.bin" MOTOROLA\r\n  TRACK 01 AUDIO\r\n    TITLE "Bir / Iki"\r\n    INDEX 01 00:00:00\r\n  TRACK 02 AUDIO\r\n    INDEX 01 00:03:00\r\n').encode())
# CloneCD
w('ccd/Oyun.img', r1); w('ccd/Oyun.sub', bytes(96*N)); w('ccd/Oyun.ccd', b'[CloneCD]\r\nVersion=3\r\n[Disc]\r\nTocEntries=4\r\n[TRACK 1]\r\nMODE=1\r\nINDEX 1=0\r\n')
# Alcohol: DVD (duz) ve alt kanalli CD, MDS ile
w('mdfdvd/Film.mdf', iso)
def mds(tracks):
    s = bytearray(0x58); s[0:16] = b'MEDIA DESCRIPTOR'; s[0x10] = 1; s[0x11] = 3; struct.pack_into('<H', s, 0x14, 1); struct.pack_into('<I', s, 0x50, 0x58)
    ses = struct.pack('<iiHBBHHII', -150, N, 1, len(tracks), 0, 1, len(tracks), 0, 0x70)
    b = b''
    for i, (mode, start, size) in enumerate(tracks):
        t = bytearray(80); t[0] = mode; t[4] = i + 1; struct.pack_into('<H', t, 0x10, size); struct.pack_into('<Q', t, 0x28, start); b += bytes(t)
    return bytes(s) + ses + b
w('mdfcd/Oyun.mdf', sub(r1), sub(a1)); w('mdfcd/Oyun.mds', mds([(0xAA, 0, 2448), (0xA9, N*2448, 2448)]))
# Nero: 150 sektor bosluk + 2048'lik veri + ses, DAOX tarifiyle
pre = bytes(150*2048); o0 = len(pre); o1 = o0 + len(iso); end = o1 + len(a1)
def dt(mode, size, i0, i1, e): return bytes(12) + struct.pack('>HB3xQQQ', size, mode, i0, i1, e)
dao = struct.pack('>I', 0) + bytes(14) + bytes([0, 0, 1, 2]) + dt(0, 2048, 0, o0, o1) + dt(7, 2352, o1, o1, end)
w('nrg/Oyun.nrg', pre, iso, a1, b'DAOX' + struct.pack('>I', len(dao)) + dao + b'END!' + bytes(4), b'NER5' + struct.pack('>Q', end))
# cok oturumlu: veri diskin 5000. sektorunden basliyor, adresler ona gore
base = 5000; m = bytearray(iso)
def fix_dir(lba, length, seen):
    if lba in seen: return
    seen.add(lba); p = lba*2048; e = p + length
    while p < e:
        n = m[p]
        if n == 0: p = (p // 2048 + 1) * 2048; continue
        ext, ln, fl = struct.unpack_from('<I', m, p+2)[0], struct.unpack_from('<I', m, p+10)[0], m[p+25]
        if fl & 2: fix_dir(ext, ln, seen)
        struct.pack_into('<I', m, p+2, ext+base); struct.pack_into('>I', m, p+6, ext+base); p += n
s = 16
while m[s*2048] != 255:
    if m[s*2048] in (1, 2):
        q = s*2048 + 156; ext, ln = struct.unpack_from('<I', m, q+2)[0], struct.unpack_from('<I', m, q+10)[0]
        for at, e in ((140, '<'), (148, '>')):                              # yol tablolari (Windows klasorleri buradan bulur)
            t = struct.unpack_from(e + 'I', m, s*2048+at)[0]; size = struct.unpack_from('<I', m, s*2048+132)[0]; p = t*2048
            while p < t*2048 + size:
                struct.pack_into(e + 'I', m, p+2, struct.unpack_from(e + 'I', m, p+2)[0] + base); p += 8 + m[p] + m[p] % 2
            struct.pack_into(e + 'I', m, s*2048+at, t+base)
        fix_dir(ext, ln, set()); struct.pack_into('<I', m, q+2, ext+base); struct.pack_into('>I', m, q+6, ext+base)
        struct.pack_into('<I', m, s*2048+80, N+base); struct.pack_into('>I', m, s*2048+84, N+base)
    s += 1
w('multisession/CDExtra.bin', raw1(bytes(m), base))
# ISZ (zlib + bzip2 + duz + sifir parcalar)
key = bytes([0xB6, 0x8C, 0xA5, 0xDE]); blk = 131072; tab = b''; body = b''; cnt = (len(iso) + blk - 1) // blk
for i in range(cnt):
    d = iso[i*blk:(i+1)*blk]
    if not any(d): t, x = 0, b''; ln = len(d)
    else:
        z = zlib.compress(d, 6); b = bz2.compress(d, 9)
        if i % 3 == 0 and len(z) < 0x3fffff: t, x = 2, z
        elif i % 3 == 1: t, x = 3, b'\0\0\0' + b[3:]
        else: t, x = 1, d
        ln = len(x)
    tab += struct.pack('<I', t << 22 | ln)[:3]; body += x
tab = bytes(v ^ key[i & 3] for i, v in enumerate(tab))
h = b'IsZ!' + struct.pack('<BBIHIBqIIBBIIIB', 64, 1, 0, 2048, N, 0, 0, cnt, blk, 3, 0, 64, 0, 64 + len(tab), 0); h += bytes(64 - len(h))
w('isz/Oyun.isz', h, tab, body)
# bozuk / yarim
w('yarim/Oyun.iso', iso[:len(iso)//3]); w('yarim/Oyun2.iso.!ut', iso[:4096]); w('yarim/Bos.iso', bytes(3000000)); w('yarim/Sacma.bin', os.urandom(400000))
print('ok', N)
