# Design

## Decided

- Always-online, persistent world.
- Unity 6.7, in 3D.
- You build a house, fill it with your stuff, and set up traps and security systems.
- Other players do the same, and break into each other's houses to steal.
- You can watch break-ins through your security system.
- The Castle Doctrine is the main inspiration. The move to 3D is the main difference.

## Open

Nothing below is decided. Each entry says what the original did and what the choice affects.

### 1. Real time or steps?
The original is turn-based: the world moves only when the robber does, and there is no randomness.
Its replays and its anti-cheat both rest on that (see the reference notes). Real time feels far more
natural in 3D, but it needs a different way to do both.

### 2. Camera
First person hides what's around the corner by itself. A higher camera makes traps easier to read,
but then the game has to hide rooms the robber hasn't seen.

### 3. What does dying cost?
In the original, everything: you lose your house and start a new life. It made the game tense, and
was one of the harshest things about it.

### 4. Must you beat your own house?
The original makes the owner reach their own vault, without tools, before the house goes live. Dying
in the attempt is a real death. This is the rule that stops people sealing the vault in concrete.

### 5. Can you be home during a break-in?
Never, in the original: a house can't be robbed while its owner is in it. Live break-ins (watching
cameras, setting off traps by hand) would be new, and would need real-time networking.

### 6. What is "your stuff"?
The original has cash, tools and paintings. In 3D, the loot could be physical objects that sit in
rooms and have to be carried out.

### 7. Who lives there?
The original has a wife and two children who can be killed. It was its most argued-over feature.

### 8. What does a break-in show you?
A replay from anywhere, as in the original, or only what your cameras could see? The second makes
camera placement, blind spots and camera-smashing part of the game.

### 9. Building
Free placement, or a grid? One floor or several? How big?
