WHILE YOU WERE OUT SERVER, version {version}

A street of your own, for you and your friends. It runs on your PC, and it's up for as long as
this program is open.

TO START IT
  Run "WhileYouWereOut.Server.exe". A window opens and says where the server is. Leave it open.
  Windows may say it doesn't know this program, because it isn't signed. Choose "More info", then
  "Run anyway". Windows Firewall may also ask whether to let it through. Say yes for private
  networks if people in your house are going to play.
  The first time, it makes a folder called "data" here. Everything the server knows is in it.

TO PLAY ON IT YOURSELF
  Start the game on this PC. On the first screen, click the server's name at the bottom, then
  "Add a server", and type localhost:5180
  The first person to sign in that way, from this PC, runs the server. That gets you the admin
  options on the pause screen: names over people's heads, whose house is whose, flying, and a
  list of players. From the list you can ban somebody, or give them premium for nothing.

TO SAY SOMETHING TO EVERYBODY
  Type it into the server's window and press Enter. It goes across every player's screen in huge
  letters for 10 seconds. The window's title shows what you've typed so far.

TO LET YOUR FRIENDS IN
  They add your server the same way, with one of the addresses the window shows:

  On your network. For people in the same house. It looks like http://192.168.1.20:5180

  Anywhere else. Give them the address ending in trycloudflare.com, which shows up a few seconds
  after the server starts. There's nothing to set up. The server gets it from Cloudflare, whose
  tunnel program is in this folder, free and with no account.
  It's a new address every time the server starts. Tell your friends the new one, and they
  choose "It has a new address" in the game. It still knows them.
  Cloudflare can see what goes through its tunnel, and makes no promise that a free one stays up.
  If you'd rather not use it, set "tunnel" to "off" in settings.json, forward port 5180 on your
  router to this PC, and give your friends your own address.

  Nobody has to make an account anywhere. Each game keeps a key of its own, and gives your server
  a key made from it that's no use on any other server.

SETTINGS
  settings.json, in this folder. Open it in Notepad, and start the server again after a change.
    name            What your street is called on the game's first screen.
    rules           What everybody starts with, what a day's pay is, and how long the police take,
                    as a percentage of the usual: 200 is twice as long. burglarHours is
                    about how many hours there are between visits from our own burglars,
                    for each house. 0 keeps them away.
    mostPlayers     How many people can be on at once. Anybody after that is told the street's full, but you
                    always fit.
    watch           false or true. See WHAT YOU CAN SEE.
    tunnel          "auto" or "off". Off means no address from Cloudflare.
    listen          Where the server answers. Change the number to use another port.
    reports         true or false. See WHAT IT SENDS, AND WHERE.
    backupTo        Another folder to keep a second copy of each backup in, such as one on
                    another drive. Write it with two backslashes: "D:\\Street backups"
    updatesFrom     Where this server gets new versions of the game from.
  Players are shown your name, your rules and whether you can watch before they sign in.

WHAT YOU CAN SEE
  You're a player on your own street, so the window tells you no more than a player gets to know.
  It shows how many people are about and whether anything's gone wrong. It shows no names, no
  addresses, and nothing about who's robbing whom.
  The admin options do show you names, on the street and on houses.
  With "watch" set to true, you can also fly through every house and see all of their cameras at
  once. Every player is told so, in red, before they sign in.
  All the same: the database is a file on your PC, and nothing can stop you opening it. So only
  play on a server run by somebody you'd trust with that, and say the same to your friends.

NEW VERSIONS
  The server fetches new versions of the game by itself and hands them to your players. It can
  only hand out the real thing: every version is signed, and the game refuses one that isn't.
  The server doesn't replace itself. When there's a newer one, the window says so, and where to
  get it. Unzip the new one and move your "data" folder into it.

IF SOMEBODY'S A PROBLEM
  Double-click admin.cmd while the server is running. It opens a window with everybody who's ever
  signed in. Kick somebody to sign them out and take them off the street; they can sign straight
  back in. Ban them, and they can't until you let them back in. Their house stays on the street,
  where it can still be robbed. The same window gives premium, renames, and finds people.
  It only opens on this PC. If you changed "listen" to another port, change it in admin.cmd too.
  Players in the game's admin options can ban too.
  The server also ignores anybody who sends far more than a game would. The window says so when it
  happens.

KEEPING IT SAFE
  The server makes a copy of everything once a day, in the "backups" folder in "data", and another
  before a new version of the server opens it for the first time. It reads each one back to be
  sure it's good. It keeps two weeks of them, and the first of each month for a year. Nothing in
  there is kept longer than that, and neither is a copy of your own called "before-" something.
  They're on the same drive as the real thing, so they won't help if the drive dies. Set backupTo
  to a folder on another one, and it keeps a second copy there.

  To put one back: close the server, open a command window in this folder, and type
      WhileYouWereOut.Server.exe --restore newest
  Use "list" in place of "newest" to see them all, or the name of the one you want. What was there
  before is kept, so you can change your mind. Everybody goes back to how they were that day.

  Only one server can use a "data" folder at a time. A second one says so, and closes.

WHAT'S IN THIS FOLDER, AND WHY
{files}
WHAT THE SERVER KEEPS
  In "data": for each player, a fingerprint of their key, the name they typed, their house,
  their money and what they own, their outfits and voice, their crew, and a recording of
  every break-in. No email addresses and no
  passwords. operators.txt in there says who runs the server.

WHAT IT SENDS, AND WHERE
  It asks the address in updatesFrom for new versions of the game. With the tunnel on, everything
  your friends send goes through Cloudflare.
  If the server itself breaks, it tells whoever makes the game what broke and where in the code, at
  that same address. Never who was on it or what they were doing. Set reports to false to stop it.
  If a friend's game breaks, that report goes from them to the makers, and not through you.
  Nothing else leaves your PC.
