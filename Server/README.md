# The server

Holds accounts, houses and the street they're on, and decides what happens in every break-in.

## Running it

1. Make a file called `signin.json` in a folder called `WhileYouWereOut-secrets` in your user folder:

   ```json
   {
     "discord": { "clientId": "", "clientSecret": "" },
     "google": { "clientId": "", "clientSecret": "" }
   }
   ```

   It stays out of this repository because anyone holding those secrets can pretend to be the game.
2. In the Discord and Google developer pages, allow these return addresses:
   `http://localhost:5180/signin/discord` and `http://localhost:5180/signin/google`.
3. `Server/run.ps1` starts it, and `-Stop` and `-Restart` do what they say. Open <http://localhost:5180> to try signing in.

## What it keeps

An account number from Discord or Google, a display name, and when the account was made. No email
addresses or passwords. For each account, it also keeps its lot, the house as it is now, and the last
version that was proved, which is the one neighbors see. Each break-in is kept too: who did it, the complete
recording, and the tapes cut from it, which are all the owner gets to see. The database is `Server/data/game.db`, which git ignores.
