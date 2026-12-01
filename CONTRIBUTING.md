# Contributing

Thanks for wanting to help. Bug reports, ideas and pull requests are all welcome.

## Reporting a bug

Open an issue with what you did, what you expected and what happened, the meter's version (*Settings → About*) and, if
it is about a number being wrong, what the game showed.

**Never attach a packet recording (`.pcap`) or a log to a public issue**: they contain your game traffic, including
character names. If a recording is needed to reproduce a problem, say so in the issue and it will be arranged privately.

## Pull requests

1. Fork the repository and create a branch from `main`.
2. Build and run the tests:

   ```bash
   dotnet build AionMeter.sln -c Release
   dotnet test tests/AionMeter.Tests
   ```

3. Keep a change to one subject, and add a test when you touch the packet parser or the trackers
   (`tests/AionMeter.Tests`): a few bytes of a packet are enough, with names and ids made up.
4. Open the pull request against `main` and describe what it changes and how you checked it.

Things that will not be merged: anything that reads or writes the game's memory, sends something to the game, or sends
a player's data anywhere without them turning it on. The meter is passive and stays that way.

## License

The project is GPL-3.0. By contributing you agree that your contribution is published under the same license.
