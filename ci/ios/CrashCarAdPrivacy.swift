import AppTrackingTransparency
import InMobiCMP
import IronSource
import UIKit

struct CrashCarConsentState {
    var loaded = false
    var geographyKnown = false
    var visible = false
    var gdprRequired = true
    var gdprChoiceReady = false
    var gdprDeviceStorageAllowed = false
    var usRequired = true
    var usChoiceReady = false

    var resolved: Bool {
        loaded && geographyKnown && !visible &&
            (!gdprRequired || gdprChoiceReady) && (!usRequired || usChoiceReady)
    }
}

@MainActor
final class CrashCarAdPrivacy: NSObject, ChoiceCmpDelegate, CCPADelegate {
    private static let vendorIDs = [
        "IronSource": "1549", "UnityAds": "1549", "Chartboost": "1601",
        "InMobi": "333", "Vungle": "667", "Facebook": "717"
    ]
    private static let networkKeys = ["IronSource", "UnityAds", "Chartboost", "InMobi", "Vungle", "Facebook"]
    var onChange: ((Bool) -> Void)?
    private var state = CrashCarConsentState()
    private var started = false
    private var requestingATT = false
    private var attemptedATT = false
    private var personalizedVendors = Set<String>()
    private var usOptOut = true
    private var appliedTracking: Bool?
    private var appliedOptOut: Bool?
    private var appliedVendors = Set<String>()
    private var revision = 0
    private var pcode: String { Bundle.main.object(forInfoDictionaryKey: "InMobiCMPPublisherCode") as? String ?? "" }

    func prepare() {
        guard !pcode.isEmpty, UIApplication.shared.applicationState == .active else {
            onChange?(false)
            return
        }
        if !started {
            started = true
            // Keep this delegate alive. ATT is requested separately, after the CMP.
            ChoiceCmp.shared.startChoice(pcode: pcode, delegate: self, ccpaDelegate: self, shouldDisplayIDFA: false)
        } else {
            evaluate()
        }
    }

    func reopen() {
        guard started else { prepare(); return }
        revision += 1
        state.visible = true
        onChange?(false)
        if state.gdprRequired || !state.usRequired {
            ChoiceCmp.shared.forceDisplayUI()
        } else {
            ChoiceCmp.shared.showUSRegulations(ccpaDelegate: self)
        }
    }

    private func evaluate() {
        revision += 1
        let current = revision
        guard state.resolved, !state.gdprRequired || state.gdprDeviceStorageAllowed else { onChange?(false); return }
        guard !requestingATT else { return }
        Task { @MainActor [weak self] in
            guard let self else { return }
            guard current == revision, state.resolved,
                  !state.gdprRequired || state.gdprDeviceStorageAllowed else { return }
            let mayAskForTracking = !state.gdprRequired || !personalizedVendors.isEmpty
            if !attemptedATT && mayAskForTracking && !usOptOut && ATTrackingManager.trackingAuthorizationStatus == .notDetermined {
                guard UIApplication.shared.applicationState == .active else { onChange?(false); return }
                attemptedATT = true
                requestingATT = true
                _ = await ATTrackingManager.requestTrackingAuthorization()
                requestingATT = false
                // ATT can change scene phase. Re-evaluate all current CMP choices.
                evaluate()
                return
            }
            let tracking = mayAskForTracking && !usOptOut && ATTrackingManager.trackingAuthorizationStatus == .authorized
            let allowedVendors = Set(Self.networkKeys.filter { key in
                tracking && (!self.state.gdprRequired || self.personalizedVendors.contains(key))
            })
            if appliedTracking != nil,
               appliedTracking != tracking || appliedOptOut != usOptOut || appliedVendors != allowedVendors {
                onChange?(false)
            }
            appliedTracking = tracking
            appliedOptOut = usOptOut
            appliedVendors = allowedVendors
            LPMPrivacySettings.setGDPRConsents(Dictionary(uniqueKeysWithValues: Self.networkKeys.map {
                ($0, NSNumber(value: allowedVendors.contains($0)))
            }))
            LPMPrivacySettings.setCOPPA(false)
            LPMPrivacySettings.setCCPA(usOptOut)
            onChange?(true)
        }
    }

    nonisolated func cmpDidLoad(info: PingResponse) {
        Task { @MainActor [weak self] in
            guard let self else { return }
            state.loaded = info.cmpLoaded && info.cmpStatus == .loaded
            state.geographyKnown = info.gdprAppliesIsKnown
            state.gdprRequired = info.gdprApplies != false
            state.usRequired = info.usRegulationApplies
            state.visible = info.displayStatus == .visible
            if !state.usRequired { usOptOut = false }
            if info.gdprApplies == true {
                ChoiceCmp.shared.getGDPRData { [weak self] data in
                    self?.didReceiveIABVendorConsent(gdprData: data, updated: false)
                }
            }
            evaluate()
        }
    }

    nonisolated func didReceiveIABVendorConsent(gdprData: GDPRData, updated: Bool) {
        Task { @MainActor [weak self] in
            guard let self else { return }
            state.gdprChoiceReady = gdprData.cmpStatus == .loaded && !gdprData.tcString.isEmpty &&
                (gdprData.eventStatus == .tcloaded || gdprData.eventStatus == .useractioncomplete)
            state.gdprDeviceStorageAllowed = state.gdprChoiceReady && gdprData.purpose.consents["1"] == true
            if ["1", "3", "4"].allSatisfy({ gdprData.purpose.consents[$0] == true }) {
                personalizedVendors = Set(Self.vendorIDs.compactMap { key, id in
                    gdprData.vendor.consents[id] == true ? key : nil
                })
            } else {
                personalizedVendors.removeAll()
            }
            evaluate()
        }
    }

    nonisolated func didReceiveUSRegulationsConsent(usRegData: USRegulationsData) {
        Task { @MainActor [weak self] in
            guard let self else { return }
            let choices = [usRegData.SaleOptOut, usRegData.SharingOptOut, usRegData.TargetedAdvertisingOptOut]
            state.usChoiceReady = !usRegData.gppString.isEmpty && choices.allSatisfy { (0...2).contains($0) }
            usOptOut = !state.usChoiceReady || choices.contains(1) || usRegData.PersonalDataConsents == 2
            evaluate()
        }
    }

    nonisolated func didReceiveCCPAConsent(string: String) {
        Task { @MainActor [weak self] in
            guard let self else { return }
            let characters = Array(string)
            state.usChoiceReady = characters.count == 4 && characters[0] == "1" &&
                [characters[1], characters[2], characters[3]].allSatisfy { [Character("Y"), "N", "-"].contains($0) }
            usOptOut = !state.usChoiceReady || characters[2] != "N"
            evaluate()
        }
    }

    nonisolated func cmpUIStatusChanged(info: DisplayInfo) {
        Task { @MainActor [weak self] in
            self?.state.visible = info.displayStatus == .visible
            self?.evaluate()
        }
    }
    nonisolated func cmpDidError(error: Error) {
        Task { @MainActor [weak self] in
            guard let self else { return }
            state.loaded = false
            started = false
            evaluate()
        }
    }
    nonisolated func userDidMoveToOtherState() {
        Task { @MainActor [weak self] in
            guard let self else { return }
            state = CrashCarConsentState()
            started = false
            personalizedVendors.removeAll()
            usOptOut = true
            onChange?(false)
            prepare()
        }
    }
    nonisolated func didReceiveNonIABVendorConsent(nonIabData: NonIABData, updated: Bool) {}
    nonisolated func didReceiveAdditionalConsent(acData: ACData, updated: Bool) {}
    nonisolated func didReceiveActionButtonTap(action: ActionButtons) {}
}
