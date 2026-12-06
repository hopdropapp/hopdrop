import Foundation
import HopdropCore

/// Invites, codes and pairing with the real core.
extension Store {
    /// Devices this Mac is paired with, nearby or not, for Settings.
    var pairedList: [Device] {
        if demo { return ringIDs.compactMap { devices[$0] }.filter(\.paired) }
        return model.pairedDevices.map { peer in
            devices[peer.id] ?? Device(id: peer.id, name: peer.name, icon: peer.kind.icon, ring: .far, angle: 0,
                                       kind: peer.kind.label, reach: .direct, paired: true)
        }
    }

    /// The number both screens show while an unpaired device is asked.
    func safetyNumber(for deviceID: String) -> String? {
        if demo { return "482 913" }
        return model.safetyNumber(for: deviceID)
    }

    /// Unpairs a device: it has to ask again, and a far one leaves the ring.
    func forgetDevice(_ id: String) {
        if demo {
            devices[id]?.paired = false
        } else {
            model.forget(id)
        }
    }

    /// Makes an invite unless the open one still has a while to go.
    func refreshInvite() {
        guard !demo, !inviteBusy else { return }
        if liveInvite != nil, inviteExpiry.timeIntervalSinceNow > 30 { return }
        inviteBusy = true
        Task { [weak self] in
            guard let self else { return }
            do {
                let invite = try await model.createInvite()
                liveInvite = invite
                inviteExpiry = Date(timeIntervalSince1970: Double(invite.expiresAtMs) / 1000)
            } catch {
                inviteFailedAt = .now
                say(.verbatim(Self.describe(error)))
            }
            inviteBusy = false
        }
    }

    /// Before using a code: a device paired already needs nothing (names keep
    /// up on their own), so say that instead of pairing again.
    func checkThenConnect(reply: Bool) {
        guard !checkingCode, !redeeming else { return }
        let code = rxInput
        checkingCode = true
        alreadyPaired = nil
        Task { [weak self] in
            guard let self else { return }
            do {
                let known = try await model.pairedDevice(forCode: code.trimmingCharacters(in: .whitespacesAndNewlines))
                checkingCode = false
                // The box changed while it looked: leave the new code alone.
                guard code == rxInput else { return }
                if let known {
                    alreadyPaired = known.name
                } else if reply {
                    replyLive()
                } else {
                    redeemLive(code)
                }
            } catch {
                checkingCode = false
                chime(.fail)
                say(.verbatim(Self.describe(error)))
            }
        }
    }

    /// The "paired already" note is read: clear the code.
    func dismissAlreadyPaired() {
        alreadyPaired = nil
        rxInput = ""
    }

    /// Uses someone's words or link: finds them, then waits for their yes.
    func redeemLive(_ code: String) {
        guard !redeeming else { return }
        redeeming = true
        let trimmed = code.trimmingCharacters(in: .whitespacesAndNewlines)
        redeemSafetyNumber = model.codeSafetyNumber(for: trimmed)
        // Words need a lookup before the other device is known: ask until it is.
        let poll = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for: .milliseconds(400))
                guard let self, self.redeeming else { return }
                let n = self.model.codeSafetyNumber(for: trimmed)
                if n != self.redeemSafetyNumber { self.redeemSafetyNumber = n }
            }
        }
        Task { [weak self] in
            defer { poll.cancel() }
            guard let self else { return }
            do {
                let peer = try await model.redeem(code)
                rxInput = ""
                liveReply = nil
                chime(.paired)
                say("Paired with \(peer.name). Files can now go both ways.")
            } catch {
                chime(.fail)
                say(.verbatim(Self.describe(error)))
            }
            redeeming = false
            redeemSafetyNumber = nil
        }
    }

    /// Makes our reply to an hd1 code, then keeps trying to get through
    /// while they paste it.
    func replyLive() {
        let code = rxInput
        do {
            liveReply = try model.replyCode(for: code)
            rxReply = true
            redeemLive(code)
        } catch {
            say(.verbatim(Self.describe(error)))
        }
    }

    func acceptReplyLive() {
        do {
            try model.acceptReply(replyInput)
            replyInput = ""
            say("Reaching out to them…")
        } catch {
            say(.verbatim(Self.describe(error)))
        }
    }

    func answerPairingLive(_ accept: Bool) {
        guard let request = model.pairRequests.first else { return }
        model.answer(request, accept: accept)
        // The invite is used up either way.
        liveInvite = nil
        if accept {
            lane = .log
            if pocket != nil { sendAfterPairing = request.peer.id }
            chime(.paired)
            say("\(request.peer.name) joined your orbit")
        } else {
            say("Not paired. The code is now void.")
        }
    }

    /// Puts new pairing requests in front of the person, and sends the pocket
    /// to a device that just paired if they asked for that.
    func syncPairing() {
        if let request = model.pairRequests.first, !seenPairRequests.contains(request.requestId) {
            seenPairRequests.insert(request.requestId)
            open(.invite)
        }
        if let id = sendAfterPairing, devices[id] != nil {
            sendAfterPairing = nil
            send(to: id)
        }
    }

    /// The message of a core error, as a sentence.
    static func describe(_ error: Error) -> String {
        let text: String
        switch error as? CoreError {
        case .Io(let m), .Network(let m), .InvalidInput(let m), .Refused(let m), .Unavailable(let m): text = m
        case .UnknownPeer: return String(localized: "That device isn’t around")
        case .UnknownTransfer: return String(localized: "That request is gone")
        case nil: text = error.localizedDescription
        }
        return text.prefix(1).uppercased() + text.dropFirst()
    }
}
