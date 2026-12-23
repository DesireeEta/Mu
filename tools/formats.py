from pathlib import Path
import soundfile as sf
import numpy as np
directory=Path('.build/格式验证')
directory.mkdir(exist_ok=True)
t=np.arange(44100*4)/44100
a=.05*np.sin(t*2*np.pi*440)
data=np.stack((a,a),axis=-1)
for suffix in ['wav','flac','aiff','ogg','opus']:
    sf.write(directory/('音乐.'+suffix),data,48000 if suffix=='opus' else 44100,**({'format':'OGG','subtype':'OPUS'} if suffix=='opus' else {}))
