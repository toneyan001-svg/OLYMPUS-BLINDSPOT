"""Render the geometric app mark as a Windows ICO using only the standard library."""
import struct,sys
from pathlib import Path
def mark(x,y):
    dx=abs(x-24)
    mint=5<y<40 and (dx<(y-5)*.57 and dx>(y-19)*.57 or dx<(y-26)*.57)
    return (205,233,98,255) if mint else (32,21,13,255)
sizes=[16,32,48,64]
directory=struct.pack('<HHH',0,1,len(sizes))
data=b''
for n in sizes:
    bitmap=bytearray()
    for j in reversed(range(n)):
        for i in range(n):
            pixels=[mark((i+x/4)*48/n,(j+y/4)*48/n) for x in range(4) for y in range(4)]
            bitmap.extend(sum(v)//16 for v in zip(*pixels))
    entry=struct.pack('<IiiHHIIiiII',40,n,2*n,1,32,0,len(bitmap),0,0,0,0)+bitmap+bytes(n*((n+31)//32)*4)
    directory+=struct.pack('<BBBBHHII',n,n,0,0,1,32,len(entry),6+16*len(sizes)+len(data))
    data+=entry
Path(sys.argv[1]).write_bytes(directory+data)
