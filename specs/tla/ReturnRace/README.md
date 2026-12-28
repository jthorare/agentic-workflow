models: src/RemoteLink/Aw.RemoteLink.Core/LinkKeeper.Race.cs src/RemoteLink/Aw.RemoteLink.Core/LinkKeeper.Reconnect.cs src/RemoteLink/Aw.RemoteLink.Core/RaceDial.cs src/RemoteLink/Aw.RemoteLink.Core/ComputerLink.Resume.cs src/RemoteLink/Aw.RemoteLink.Core/LinkStateBox.cs

# ReturnRace

The race after a return or a changed network, for one computer: the old tunnel is asked, a dial may start beside it, one of the two stays. Run it with `scripts/tlc-check.sh --witnesses specs/tla/ReturnRace`.

- `OneTunnel`: while the keeper watches a link, nothing else is open or opening.
- `NothingOpenWhenLocked`, `NoRaceDialAway`: see the module.
- `HungLeadsToDial`: an old tunnel that says nothing with the app on the screen gets a dial over the network as it is now. `gaps/NoDialForANewRound.cfg` is the first version of this card, which fails it.

The waits between tries, the 2 s between the starts of any two dials of a lost or raced link, and the host key and install id checks are not modelled. The checks are steps of the dial, and `ReturnRaceTests` covers them.
The rest of the link (calls, pairing, scripts) is `specs/tla/PhoneLink`, which does not model this race.
