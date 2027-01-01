Deltempo interface sounds
=========================

Provenance : Mixkit interface sound effects (mixkit.co/free-sound-effects/interface/)
License    : Mixkit Sound Effects Free License - items may be used in commercial
             and non-commercial projects for free, as part of an End Product
             incorporating the item with other material. The items must not be
             redistributed on their own, claimed as one's own, or registered on
             a rights-management service. See https://mixkit.co/license/
             (Sound Effects Free License, modal "sfxFree").

Selected cues (Mixkit item IDs):

  click.wav    Mixkit #2568 "Cool interface click tone"   trimmed to 80 ms
  success.wav  Mixkit #1107 "Page forward single chime"  trimmed to 680 ms
  warning.wav  Mixkit #2569 "Negative tone interface tap" trimmed to 360 ms
  error.wav    Mixkit #1110 "Click error"                trimmed to 460 ms

Processing applied (the only changes made to the source files):

  * stereo down-mixed to mono;
  * the leading transient / audible body kept and the long original tail cut to
    the durations above, so no cue exceeds the app's 700 ms budget and the click
    stays under 100 ms;
  * a 0.5 ms fade-in and a raised-cosine fade-out applied so nothing starts or
    ends on a non-zero sample (a step is an audible pop);
  * DC removed and peak-scaled to 0.75 at write time; SoundService then
    re-normalises each cue to its own target level at load time.
  Converted to mono 44.1 kHz 16-bit PCM WAV, the format SoundService requires.
