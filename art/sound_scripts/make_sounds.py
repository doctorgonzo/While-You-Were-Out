"""Build every sound in the brief from the Sonniss GDC bundle sources.  Run: python3 make_sounds.py <out_dir>"""
import sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sfx import *

OUT = sys.argv[-1]; os.makedirs(OUT, exist_ok=True)
CREDITS = {}            # file -> list of source descriptions
def credit(name, *srcs): CREDITS.setdefault(name, []).extend(s for s in srcs if s not in CREDITS.get(name, []))
def out(name, x, loop=False): return write(f"{OUT}/{name}.wav", x, loop)

# ---------------------------------------------------------------- sources
FFW   = "TheWorkRoom - Flip Flops/FFW003.wav"
FFG   = "TheWorkRoom - Flip Flops/FFG002.wav"
STICK = "344 Audio - Historical Weapons Vol. 2/WEAPBlnt_Spear And Stick Impact, Wooden MKH 2_344 Audio_Medieval Weapons Vol 2.wav"
PUNCH = "344 Audio - Cinematic Fight Vol. 1/FGHTImpt_4 x Punch, Body 02_344 Audio_Cinematic Fight Vol 1.wav"
CASED = "InMotionAudio - Instrument Case/OBJLug_CaseDown_Concrete12_InMotionAudio_InstrumentCase.wav"
SUITC = "344 Audio - Antique Luggage/OBJLug_Suitcase Opening and Closing, Antique Suitcase_344 Audio_Antiques - Luggage_01.wav"
SUITL = "344 Audio - Antique Luggage/OBJLug_Suitcase Being Locked, Antique Suitcase 1_344 Audio_Antiques - Luggage.wav"
GRAB  = "InMotionAudio - Christmas Cracker/OBJMisc_Cracker_Grab02_InMotionAudio_ChristmasCracker.wav"
SAXG  = "InMotionAudio - Saxophone/MUSCInst_Grabandrelease30_InMotionAudio_Saxophone.wav"
HANDL = "InMotionAudio - Instrument Case/OBJLug_Handle_Movement15_InMotionAudio_InstrumentCase.wav"
PAT   = "InMotionAudio - Foley T-Shirt/FOLYClth_SinglePats04_InMotionAudio_FoleyT-Shirt.wav"
CLOTH1 = "InMotionAudio - Foley T-Shirt/FOLYClth_ClothMovement24_InMotionAudio_FoleyT-Shirt.wav"
CLOTH2 = "InMotionAudio - Foley T-Shirt/FOLYClth_ClothMovement29_InMotionAudio_FoleyT-Shirt.wav"
LATCH = "Epic Stock Media - HD Lock And Mechanism Sound Design Kit/MECHLtch_Click Deep Mechanism Latch Button Nearfield Thunk 02_ESM_HDLM.wav"
CREAK = "344 Audio - Cinema Experience Vol. 1/FOLYProp_Sitting Down, Creaky Seat, Squeaks 3_344 Audio_CInema Experience.wav"
WHOOSH = "344 Audio - Elemental Palette Designed Vol. 1/WINDDsgn_Wind, Rush, Whoosh, Long x5 01_344 Audio_Elemental Palette Designed Vol 1.wav"
TIRE  = "Epic Stock Media - HD Game Materials/METLImpt_Metal Old File Impact Tap Against Tire Iron Metallic Hit 01_ESM_HDGM.wav"
PIPE  = "InMotionAudio - Sinister Textures 5/GOREMisc_Concrete_MetalPipe02_InMotionAudio_SinisterTextures5.wav"
MHIT  = "David Dumais Audio - Melee Weapons Sound Effects Pack 2/METLImpt_METAL SWING HIT Weapon Swing To Metallic Body Impact And Resonant Tail 01_DDUMAIS_MWP2.wav"
GEOF  = "The Noisery - Moaning Metal/DSGNImpt_Metal Hit Thud Thump Low Ring Geofon 1_The Noisery_Moaning Metal.wav"
ICEC  = "Alexander Kopeikin - 100 kHz Designed Ice/ice, block of ice crushed, heavy-015.wav"
ICES  = "Alexander Kopeikin - 100 kHz Designed Ice/ice, crack, ice block snapping-001.wav"
SHATT = "Epic Stock Media - Tower Defense Game/ICEBrk_Skill Freeze Whoosh Break Impact Layered Movement Shatter 03_ESM_TDG.wav"
SHARD = "Epic Stock Media - Elemental Mutation Whooshes and Impacts/GLASMvmt_Whoosh Glass Crystal Fragments Sharp Shards Dry 05_ESM_EMWI.wav"
BASK  = "InMotionAudio - Washing Basket Foley/FOLYMisc_WashingBasket_Pats&Movement43_InMotionAudio_WashingBasketFoley.wav"
COUNT = "Epic Stock Media - HD Lock And Mechanism Sound Design Kit/MACHMech_Mechanism Counting Machine Interact Loose Container Short 01_ESM_HDLM.wav"
ARC   = "InMotionAudio - Arc/ELECArc_ArcDesign15_InMotionAudio_Arc.wav"
ARCPU = "InMotionAudio - Arc/ELECArc_ArcPowerUpDesign04_InMotionAudio_Arc.wav"
BUZZ  = "InMotionAudio - Arc/ELECBuzz_Buzz27_InMotionAudio_Arc.wav"
EHUM  = "344 Audio - East Coast America Vol. 1/AMBSubn_Electricity Hum, Lightbulb,  Coil Pickup 01_344 Audio_East Coast America.wav"
EIMP  = "Epic Stock Media - Elemental Mutation Whooshes and Impacts/ELECMisc_Impact Electric Tonal Deep Movement Motion Hiss Glitch 01_ESM_EMWI.wav"
PANT  = "SoundBits - Vox Hominis - Human Effort Voices/HMNBrth_Panting Male 02 04_SNDBTS_VH.wav"
DIAL  = "344 Audio - Antique Telephone/COMTelph_Antique Telephone Rotary Dial Number  9_344 Audio_Antiques - Telephone.wav"
WHEEL = "Sonic Bat - Vintage Radio/SBvr_Mode Select Wheel 006.wav"
POWER = "Sonic Bat - Vintage Radio/SBvr_Power Button 003.wav"
CDOOR = "SoundBits - Cars - Mad Mustang Mercury/VEHDoor_Car Foley Car Door Open and Close Exterior 04 Perspective A_SNDBTS_CRS-MMM.wav"
DRIVE = "SoundBits - Cars - Mad Mustang Mercury/VEHCar_Various Driving at Slow Speed 15 06_SNDBTS_CRS-MMM.wav"
SKID  = "SoundBits - Cars - Mad Mustang Mercury/VEHSkid_Tire Skids on Gravel 15 06_SNDBTS_CRS-MMM.wav"
BEEP  = "InMotionAudio - Medical Thermometer/BEEPMed_Thermometer_Beep11_InMotionAudio_MedicalThermometer.wav"
CRICK = "344 Audio - East Coast America Vol. 1/AMBSubn_Ambience, Forest Crickets, Birds, Connecticut 02_344 Audio_East Coast America.wav"
TRAFF = "SoundBits - Pass-By - Trains, Trucks & Cars 2/AMBTraf_Traffic Multiple Cars Passing By 25_SNDBTS_PB-TTC2.wav"
FRIDGE = "Jake Fielding - Fridge Hums Vol.2/MACHAppl_Rhythmic Electric Fridge Hum, Buzz, Static,_Jake Fielding_Fridge Hums Pt2.wav"
CLOCK = "344 Audio - Antique Clocks/CLOCKTick_Crooked Antique Clock_344 Audio_Antique Clocks.wav"
TYPEW = "344 Audio - Antique Typewriter/COMType_Typewriter Carriage Movement, Typewriter_344 Audio_Antiques - Typewriter_01.wav"
UICLK = "Epic Stock Media - Board Game - Sound Set Kit for Tabletop and Digital Games/UIClick_UI Button Analog Vintage Double Click Neutral Dry Press 11_ESM_BG.wav"
CASEC = "InMotionAudio - Instrument Case/OBJLug_Case_Closed06_InMotionAudio_InstrumentCase.wav"
STATIC = "Epic Stock Media - Fake Advertisements and Radio Sound Effects Audio Construction Kit/COMStatic_Radio Ham Loop Static Hum Active Powered On Garbled Noise 01_ESM_FA.wav"
SWITCH = "InMotionAudio - USA Hotel/MECHClik_USALightSwitch_On05_InMotionAudio_USAHotel.wav"

def ev(src, a, b, pre=.004):
    """An event cut from a..b, starting at its loudest transient."""
    return from_peak(load(src, a, b), pre)

# ================================================================ sounds the game already plays
# step_wood x6 (0.15 s): a soft sole on a wooden floor. Short wooden knocks, slowed down and
# muffled so they read as a floorboard thump, with a faint scuff of cloth on top.
for i, (a, b, p) in enumerate([(2.55, 2.70, .62), (3.44, 3.60, .58), (5.78, 5.95, .66),
                               (7.02, 7.20, .60), (8.57, 8.74, .64), (9.31, 9.48, .57)]):
    knock = lp(pitch(ev(STICK, a, b, .002), p), 1400)
    scuff = hp(load(PAT, .08, .2), 1500)
    x = mix((knock, 0, 0), (lp(knock, 300), 0, -2), (scuff, .005, -20))
    out(f"step_wood_{i+1:02d}", fit(x, .15, .07)); credit(f"step_wood_{i+1:02d}", STICK, PAT)

# land x3 (0.3 s): body weight landing — punch-to-body thumps, lowered and darkened, with a sole slap
for i, (a, b) in enumerate([(.17, .5), (1.13, 1.6), (2.17, 2.5)]):
    body = lp(pitch(ev(PUNCH, a, b), .78), 2200)
    sole = lp(ev(STICK, 2.55, 2.7, .002), 2500)
    x = mix((body, 0, 0), (sole, .003, -8))
    out(f"land_{i+1:02d}", fit(x, .3, .1)); credit(f"land_{i+1:02d}", PUNCH, STICK)

# thud x3 (0.4 s): something heavy put down
thuds = [lp(ev(CASED, 0, .6), 5000), lp(pitch(ev(SUITC, 5.70, 6.10), .85), 4000), lp(pitch(ev(SUITC, 6.15, 6.9), .8), 3500)]
for i, t in enumerate(thuds):
    x = mix((t, 0, 0), (lp(pitch(ev(PUNCH, 3.17, 3.6), .6), 600), 0, -6))
    out(f"thud_{i+1:02d}", fit(x, .4, .12)); credit(f"thud_{i+1:02d}", CASED if i == 0 else SUITC, PUNCH)

# take x3 (0.2 s): grabbing an item
for i, x in enumerate([load(GRAB, .07, .32), load(SAXG, 0, .2), mix((load(HANDL, .04, .14), 0, 0), (hp(load(PAT, .08, .25), 800), .01, -6))]):
    out(f"take_{i+1:02d}", fit(hp(x, 120), .2, .06))
credit("take_01", GRAB); credit("take_02", SAXG); credit("take_03", HANDL, PAT)

# doors x2 each (0.5 s): hollow wooden front door, built from a latch, wood knocks and a hinge creak
latch = load(LATCH, 0, .2)
creak_src = load(CREAK)
for i, (p, cr) in enumerate([(1.0, 0), (.9, 1)]):
    l = lp(pitch(latch, .8*p), 7000)
    # creak: a slice of the seat squeak, high-passed so it reads as a hinge
    ca = int((.9 + cr*.5)*SR); creak = hp(creak_src[ca:ca + int(.35*SR)], 400)
    creak = creak / (np.abs(creak).max() + 1e-9)
    x = mix((l, 0, 0), (fade(creak, .05, .1), .06, -6))
    out(f"door_open_{i+1:02d}", fit(x, .5, .12)); credit(f"door_open_{i+1:02d}", LATCH, CREAK)
for i, (a, b, p) in enumerate([(1.96, 2.16, .5), (7.02, 7.2, .48)]):
    slab = lp(pitch(ev(STICK, a, b, .002), p), 1800)          # big hollow panel
    frame = lp(pitch(ev(PUNCH, 2.17, 2.5), .7), 900)          # weight of the door meeting the frame
    x = mix((slab, 0, 0), (frame, 0, -3), (lp(pitch(latch, .9), 7000), .012, -9))
    out(f"door_close_{i+1:02d}", fit(x, .5, .15)); credit(f"door_close_{i+1:02d}", STICK, PUNCH, LATCH)

# swing x3 (0.25 s): crowbar through the air
w = load(WHOOSH)
for i, (a, p) in enumerate([(.20, 1.25), (.40, 1.1), (.55, 1.4)]):
    seg = pitch(w[int(a*SR):int((a + .4)*SR)], p)
    x = lp(hp(seg, 250), 6000)
    out(f"swing_{i+1:02d}", fade(fit(x, .25, .09), .04, 0)); credit(f"swing_{i+1:02d}", WHOOSH)

# clank x4 (0.3 s): crowbar hitting a wall
clanks = [ev(TIRE, .1, .45), ev(PIPE, 0, .44), ev(MHIT, 0, 2.9), pitch(ev(TIRE, .1, .45), .85)]
for i, c in enumerate(clanks):
    x = mix((hp(c, 150), 0, 0), (lp(ev(STICK, 1.96, 2.16, .002), 1200), 0, -12))   # a little wall body
    out(f"clank_{i+1:02d}", fit(x, .3, .1))
credit("clank_01", TIRE, STICK); credit("clank_02", PIPE, STICK); credit("clank_03", MHIT, STICK); credit("clank_04", TIRE, STICK)

# smash_glass x3 (1 s): window breaking — layered ice cracks/crushes for the break, glass shards for the fall
for i, (crack, crush_g, pv) in enumerate([((.5, 1.8), 0, 1.0), ((1.84, 2.2), -2, 1.08), ((.5, 1.8), -4, .93)]):
    hit = hp(pitch(ev(ICES, *crack, .002), pv), 400)
    crush = hp(ev(ICEC, .2, 1.7, .002), 300)
    shards = hp(load(SHARD, .25, 1.6), 1500)
    sh = hp(ev(SHATT, 0, 1.5, .002), 500)
    x = mix((hit, 0, 0), (crush, .01, crush_g - 2), (sh, .0, -6), (fade(shards, .02, .3), .12, -4))
    out(f"smash_glass_{i+1:02d}", fit(x, 1.0, .35)); credit(f"smash_glass_{i+1:02d}", ICES, ICEC, SHATT, SHARD)

# smash_camera x2 (0.6 s): plastic housing cracking, loose parts rattling, a short electrical spit
for i, (a, b) in enumerate([(.12, .45), (1.11, 1.4)]):
    plastic = hp(ev(BASK, a, b, .002), 200)
    rattle = hp(load(COUNT, 0, .25), 800)
    spit = hp(fade(load(ARC, 0, .25), 0, .1), 2000)
    x = mix((plastic, 0, 0), (rattle, .03, -6), (spit, .05 + i*.03, -12))
    out(f"smash_camera_{i+1:02d}", fit(x, .6, .2)); credit(f"smash_camera_{i+1:02d}", BASK, COUNT, ARC)

# plate_click (0.1 s): the deep mechanism latch — quiet, short, unmistakable
out("plate_click", fit(lp(load(LATCH, 0, .2), 9000), .1, .03)); credit("plate_click", LATCH)

# electric_hum (2 s loop): coil hum with a little arc buzz on top
hum = load(EHUM, 10, 13.5); bz = load(BUZZ, 2, 5.5)
x = mix((hp(hum, 40), 0, 0), (hp(bz, 1500), 0, -16))
out("electric_hum", make_loop(x, 2.0, .4), loop=True); credit("electric_hum", EHUM, BUZZ)

# zap x2 (1 s): electrocution
z1 = mix((load(ARC, 0, 1.0), 0, 0), (lp(load(EIMP, 0, 1.0), 3000), 0, -8))
z2 = mix((load(ARCPU, 2.0, 3.1), 0, 0), (load(ARC, 0, .6), 0, -4))
for i, z in enumerate([z1, z2]):
    out(f"zap_{i+1:02d}", fit(hp(z, 80), 1.0, .3))
credit("zap_01", ARC, EIMP); credit("zap_02", ARCPU, ARC)

# ================================================================ new sounds
# step_grass x4: soft granular crunch, cut before the sandal slap at the end of each step
for i, a in enumerate([4.38, 5.47, 6.575, 7.655]):
    x = lp(hp(load(FFW, a, a + .2), 150), 6500)
    out(f"step_grass_{i+1:02d}", fit(x, .15, .07)); credit(f"step_grass_{i+1:02d}", FFW)
# step_path x4: gravel crunch
for i, a in enumerate([5.46, 6.155, 7.01, 10.055]):
    x = hp(load(FFG, a, a + .2), 120)
    out(f"step_path_{i+1:02d}", fit(x, .15, .07)); credit(f"step_path_{i+1:02d}", FFG)

# pit_fall x2 (1 s): a falling rush, then a heavy landing on spikes and dirt
for i, (a, p) in enumerate([(.1, .8), (.15, .7)]):
    rush = fade(lp(pitch(w[int(a*SR):int((a + .5)*SR)], p), 3000), .25, .05)
    impact = mix((lp(pitch(ev(PUNCH, 1.13, 1.6), .7), 2500), 0, 0), (lp(ev(CASED, 0, .6), 4000), .01, -4),
                 (hp(load(FFG, 6.155, 6.5), 300), .02, -8))
    grunt = lp(load(PANT, 1.185, 1.6), 5000)
    impact = impact / (np.abs(impact).max() + 1e-9)                 # tame the hit so the rush is heard
    rush = rush / (np.abs(rush).max() + 1e-9)
    x = mix((rush, 0, -3), (impact, .55, 0), (fade(grunt, .01, .15), .58, -12))
    out(f"pit_fall_{i+1:02d}", fit(x, 1.0, .25)); credit(f"pit_fall_{i+1:02d}", WHOOSH, PUNCH, CASED, FFG, PANT)

# vault_wheel (2 s loop): heavy wheel turning — ratchet whirr from a rotary dial, slowed and weighted,
# with a detent click every half second
d = pitch(load(DIAL, .83, 2.25), .62)
d = np.concatenate([d, d[::-1], d])                        # enough material for a loop
clk = lp(pitch(load(WHEEL, 0, .1), .55), 5000)
layers = [(lp(d, 6000), 0, 0)] + [(clk, t, -4) for t in (.05, .55, 1.05, 1.55, 2.05)]
out("vault_wheel", make_loop(mix(*layers), 2.0, .2), loop=True); credit("vault_wheel", DIAL, WHEEL)

# vault_open (1 s): three heavy bolts, then the big door swinging free
bolt = lambda a, b, g: (lp(pitch(ev(SUITL, a, b, .002), .6), 4000), 0, g)
b1 = lp(pitch(ev(SUITL, 2.1, 2.6, .002), .6), 4000); b2 = lp(pitch(ev(SUITL, .75, .95, .002), .55), 4000)
door = lp(ev(GEOF, 0, 4.3, .002), 2500)
x = mix((b1, 0, 0), (b2, .14, -2), (b1, .28, -3), (fade(door, .0, .4), .42, -2),
        (hp(creak_src[int(1.4*SR):int(1.9*SR)], 300), .45, -14))
out("vault_open", fit(x, 1.0, .3)); credit("vault_open", SUITL, GEOF, CREAK)

# window_climb x2 (0.8 s): clothing scraping over the sill and a breath of effort
for i, (cl, br) in enumerate([(CLOTH1, (1.185, 1.6)), (CLOTH2, (2.5, 2.93))]):
    c = hp(load(cl, 0, .8), 150)
    b = lp(load(PANT, *br), 6000)
    x = mix((c, 0, 0), (fade(b, .02, .15), .18, -5), (lp(ev(STICK, 3.44, 3.6, .002), 1500), .5, -12))
    out(f"window_climb_{i+1:02d}", fit(x, .8, .2)); credit(f"window_climb_{i+1:02d}", cl, PANT, STICK)

# van_door (0.8 s): the slam
x = load(CDOOR, 1.70, 2.6)
out("van_door", fit(hp(x, 40), .8, .25)); credit("van_door", CDOOR)

# van_drive_off (4 s): engine pulling away with a spit of gravel, fading into the distance
eng = load(DRIVE, 6.0, 10.5)
t = np.linspace(0, 1, len(eng)); far = lp(eng, 1200)
eng = eng*(1 - t)**1.5 + far*(1 - (1 - t)**1.5)*np.clip(1 - t*.9, 0, 1)
gravel = fade(hp(load(SKID, 1.0, 2.4), 300), .02, .6)
x = mix((eng, 0, 0), (gravel, .05, -7))
out("van_drive_off", fit(x, 4.0, 1.2)); credit("van_drive_off", DRIVE, SKID)

# panel_beep (0.15 s)
out("panel_beep", fit(load(BEEP, 0, .2), .15, .02)); credit("panel_beep", BEEP)

# night_outside (30 s loop): crickets and birds, with distant traffic far down the street
cr = load(CRICK, 2, 34.5)
tr = lp(hp(load(TRAFF), 60), 700)
tr = np.concatenate([tr, tr])[:len(cr)]
x = mix((hp(cr, 80), 0, 0), (tr, 0, -16))
out("night_outside", make_loop(x, 30.0, 2.0), loop=True); credit("night_outside", CRICK, TRAFF)

# house_inside (30 s loop): fridge hum, a ticking clock, two floor creaks
fr = load(FRIDGE, 3, 35.5); ck = load(CLOCK, 3, 35.5)
cr1 = hp(creak_src[int(.9*SR):int(1.5*SR)], 200); cr2 = hp(pitch(creak_src[int(1.6*SR):int(2.3*SR)], .8), 200)
x = mix((hp(fr, 30), 0, 0), (hp(ck, 300), 0, -11), (fade(cr1, .05, .2), 9.0, -20), (fade(cr2, .05, .2), 21.5, -22))
out("house_inside", make_loop(x, 30.0, 2.0), loop=True); credit("house_inside", FRIDGE, CLOCK, CREAK)

# tape_start / tape_stop (0.5 s): VCR button, then the transport engaging / stopping
btn = load(POWER, .12, .3)
mech = lp(pitch(load(COUNT, 0, .25), .7), 6000)
clunk = lp(pitch(ev(TYPEW, 2.5, 2.8, .002), .7), 5000)
out("tape_start", fit(mix((btn, 0, 0), (mech, .08, -5), (clunk, .2, -3)), .5, .12)); credit("tape_start", POWER, COUNT, TYPEW)
stopb = load(UICLK, 0, .17)
thunk = lp(pitch(ev(CASEC, 0, .6, .002), .8), 3000)
out("tape_stop", fit(mix((stopb, 0, 0), (thunk, .09, -2), (mech, .1, -12)), .5, .15)); credit("tape_stop", UICLK, CASEC, COUNT)

# tape_hiss (5 s loop): VHS hiss — shaped noise made for the game, with a faint mains hum
n = noise(5.6, 7, 'pink'); hs = lp(hp(n, 1800), 12000)
hm = hp(load(EHUM, 20, 25.6), 40)
out("tape_hiss", make_loop(mix((hs, 0, 0), (lp(hm, 400), 0, -22)), 5.0, .5), loop=True); credit("tape_hiss", "made for this game (generated noise)", EHUM)
# tape_static (5 s loop): signal lost — radio static
st = hp(load(STATIC, 1, 6.6), 150)
out("tape_static", make_loop(st, 5.0, .5), loop=True); credit("tape_static", STATIC)

json.dump(CREDITS, open(f"{OUT}/_credits.json", "w"), indent=1)
print("written:", len(CREDITS))
