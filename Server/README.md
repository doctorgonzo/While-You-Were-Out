# The server

Holds accounts for now. Houses and break-ins come next.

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
3. `dotnet run --project Server`, then open <http://localhost:5180> to try signing in.

## What it keeps

An account number from Discord or Google, a display name, and when the account was made. No email
addresses or passwords. The database is `Server/data/game.db`, which git ignores.
