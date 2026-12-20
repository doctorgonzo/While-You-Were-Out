"""Art brief 15, part 3: tv_cooking, tv_soap, tv_late_movie. Same sheets as tv_shows.py (4 x 4 frames of 512 x 384, loop at 16).
Run: python3 tv_shows2.py <out_dir>"""
import sys, os, math, random
_src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "tv_shows.py")).read().split("# ---------------- news")[0]
exec(_src)                                   # sheet, R, P, C, LN, limb, person, hexc, FW, FH, N, TAU

# ---------------- cooking: cheerful chef, pan catches fire, less cheerful chef ----------------
def cooking(c, k, t):
    R(c, 0, 0, FW, FH, '#f2d9a8')
    for i in range(9):                                                                     # tiled kitchen wall
        for j in range(4): R(c, i*60 + 4, j*60 + 4, 54, 54, '#e9c98e')
    R(c, 0, 250, FW, 134, '#8a5a32'); R(c, 0, 250, FW, 12, '#b07a48')                     # counter
    R(c, 300, 236, 150, 20, '#2a2a2a'); C(c, 375, 236, 4, '#c43b3b')                       # stove top
    # phase: 0-5 cheerful, 6-9 fire grows, 10-15 sad chef, fire out (loops back to cheerful with a fresh pan? keep: smoke fades)
    fire = max(0.0, math.sin(t*TAU))                                                       # one flare-up per loop
    sad = t > .5
    # pan
    R(c, 330, 220, 90, 16, '#333'); R(c, 420, 224, 60, 8, '#333')
    if fire > .05:
        for j in range(6):
            h = fire*(60 + 30*math.sin(k*1.7 + j)); x = 336 + j*14
            P(c, [(x, 220), (x + 14, 220), (x + 7, 220 - h)], '#ff7a1a'); P(c, [(x + 3, 220), (x + 11, 220), (x + 7, 220 - h*.6)], '#ffd040')
    else:
        for j in range(3):                                                                  # smoke afterwards
            p = (t*3 + j/3) % 1; C(c, 370 + 20*math.sin(p*6), 210 - p*120, 10 + 18*p, '#9a9a9a', .6*(1 - p))
    # chef: white jacket, tall hat
    face_y = 120
    person(c, 160, 200, 1.0, '#f0ece0', '#e8b890', '#5a3a1a', mouth_open=(k % 2 == 0 and not sad), arm_r=(-.6 if not sad else .1), arm_l=(.5 if not sad else -.2))
    R(c, 128, 80, 64, 44, '#f0ece0'); C(c, 140, 80, 18, '#f0ece0'); C(c, 160, 72, 22, '#f0ece0'); C(c, 180, 80, 18, '#f0ece0')   # toque
    if sad:                                                                                   # frown and soot
        R(c, 148, 170, 24, 4, '#f0ece0'); R(c, 146, 176, 6, 4, '#5a1820'); R(c, 168, 176, 6, 4, '#5a1820'); R(c, 150, 172, 20, 4, '#5a1820')
        for j in range(5): C(c, 140 + j*9, 150 + (j % 2)*8, 4, '#3a3a3a', .7)
    else:
        R(c, 146, 168, 28, 6, '#5a1820'); R(c, 142, 164, 6, 6, '#5a1820'); R(c, 172, 164, 6, 6, '#5a1820')   # big grin
    R(c, 20, 210, 40, 40, '#c43b3b'); R(c, 66, 200, 26, 50, '#e8e0c8'); C(c, 79, 196, 8, '#3f9a45')   # ingredients
sheet("tv_cooking", cooking)

# ---------------- soap: two people in a living room, one keeps turning slowly to the camera ----------------
def soap(c, k, t):
    R(c, 0, 0, FW, FH, '#7a4a5a')
    R(c, 0, 0, FW, 230, '#9a6070')
    for i in range(8): R(c, i*64 + 30, 0, 6, 230, '#8a5565')                              # striped wallpaper
    R(c, 330, 40, 120, 90, '#e0c080'); R(c, 338, 48, 104, 74, '#6a8aa0')                   # framed picture
    R(c, 40, 250, 200, 70, '#4a6a5a'); R(c, 40, 230, 200, 30, '#5a7a6a')                   # sofa
    R(c, 0, 320, FW, 64, '#5a3a2a')
    C(c, 470, 220, 30, '#e8d890', .9); R(c, 466, 250, 8, 70, '#c0a060')                     # lamp
    # the woman, stays in profile facing right, hand to her chest
    person(c, 140, 200, 1.0, '#c43b6a', '#e8c0a0', '#8a3a1a', mouth_open=(k % 4 == 1), arm_l=.2)
    R(c, 104, 110, 70, 26, '#8a3a1a'); R(c, 100, 120, 20, 70, '#8a3a1a')                     # big hair
    # the man turns slowly from her to the camera and back: one turn per loop
    turn = (1 - math.cos(t*TAU))/2                                                            # 0 = profile, 1 = facing camera
    x = 340
    R(c, x - 46, 200, 92, 90, '#2a2a4a'); P(c, [(x - 10, 200), (x + 10, 200), (x, 240)], '#f0f0f0')   # suit, shirt
    w = 40 + 20*turn
    R(c, x - w/2, 130, w, 60, '#e0b090')                                                     # head widens as it turns
    R(c, x - w/2 - 2, 120, w + 4, 18, '#2a1a10')
    if turn > .5:                                                                             # full face, eyebrow raised, dramatic
        R(c, x - 14, 150, 8, 8, '#1b1b24'); R(c, x + 6, 150, 8, 8, '#1b1b24'); R(c, x + 4, 140, 14, 4, '#2a1a10'); R(c, x - 16, 144, 12, 4, '#2a1a10')
        R(c, x - 8, 174, 16, 4, '#5a1820')
    else:                                                                                     # profile looking left at her
        R(c, x - w/2 + 4, 150, 8, 8, '#1b1b24'); R(c, x - w/2 - 6, 160, 8, 10, '#e0b090')
    # slow dramatic zoom vignette
    for j in range(6): c.rectangle(j*4, j*4, FW - j*8, FH - j*8); c.set_line_width(4); c.set_source_rgba(0, 0, 0, .1*turn); c.stroke()
sheet("tv_soap", soap)

# ---------------- late movie: black and white, rubber monster, cardboard city ----------------
def late_movie(c, k, t):
    sky = '#2e2e2e'; R(c, 0, 0, FW, FH, sky)
    rnd = random.Random(4)
    for i in range(14):                                                                        # cardboard skyline, wobbly
        x = i*40 - 10; h = rnd.randint(60, 170); wob = 2*math.sin(t*TAU*2 + i)
        R(c, x, 300 - h + wob, 36, h + 90, ['#6a6a6a', '#7a7a7a', '#5a5a5a'][i % 3])
        for j in range(int(h/22)):
            for q in range(2):
                if rnd.random() < .5: R(c, x + 6 + q*14, 310 - h + j*22 + wob, 8, 10, '#b8b8b8')
    R(c, 0, 330, FW, 54, '#3a3a3a')
    # the monster stomps in place, arms up, tail swinging (one stomp cycle twice per loop)
    step = math.sin(t*TAU*2); mx, my = 250, 300 + 6*abs(step)
    R(c, mx - 50, my - 170, 100, 140, '#909090')                                               # body
    for j in range(5): P(c, [(mx - 10 + j*0, my - 175 - j*18), (mx + 30, my - 165 - j*18), (mx + 10, my - 155 - j*18)], '#c0c0c0')   # back spikes
    R(c, mx - 40, my - 230, 80, 64, '#909090'); R(c, mx - 30, my - 190, 60, 18, '#c8c8c8')   # head, jaw
    for j in range(5): P(c, [(mx - 28 + j*12, my - 190), (mx - 22 + j*12, my - 190), (mx - 25 + j*12, my - 182)], '#f0f0f0')   # teeth
    R(c, mx - 24, my - 220, 12, 10, '#f0f0f0'); R(c, mx + 12, my - 220, 12, 10, '#f0f0f0')   # googly eyes
    R(c, mx - 20 + 2*step, my - 218, 6, 6, '#111'); R(c, mx + 16 - 2*step, my - 218, 6, 6, '#111')
    limb(c, mx - 50, my - 150, 2.4 + .3*step, 60, 22, '#909090'); limb(c, mx + 50, my - 150, -2.4 + .3*step, 60, 22, '#909090')   # arms up
    R(c, mx - 40, my - 30, 30, 40 - 10*step, '#808080'); R(c, mx + 10, my - 30, 30, 40 + 10*step, '#808080')   # legs
    c.save(); c.translate(mx + 40, my - 60); c.rotate(-.6 + .3*math.sin(t*TAU*2)); R(c, 0, -12, 110, 24, '#808080'); c.restore()   # tail
    R(c, mx - 4, my - 160, 3, 120, '#6a6a6a', .5)                                              # the zip down its back, ha
    # a toy plane on a visible string, circling once per loop
    a = t*TAU; px, py = 400 + 70*math.cos(a), 90 + 30*math.sin(a)
    LN(c, px, 0, px, py, 1, '#cfcfcf'); R(c, px - 20, py - 4, 40, 8, '#d0d0d0'); R(c, px - 4, py - 14, 8, 28, '#d0d0d0')
    # film scratches and flicker
    for j in range(3):
        x = (rnd.randint(0, FW) + k*37*j) % FW; LN(c, x, 0, x + 3, FH, 1, '#e8e8e8', .35)
    if k % 5 == 2: R(c, 0, 0, FW, FH, '#ffffff', .06)
    for j in range(40): C(c, (j*97 + k*131) % FW, (j*53 + k*71) % FH, 1.2, '#dddddd', .4)
sheet("tv_late_movie", late_movie)
