import IronSource
import UIKit

@MainActor
final class CrashCarAds: NSObject, LPMInterstitialAdDelegate {
    private let privacy = CrashCarAdPrivacy()
    private var initializing = false
    private var initialized = false
    private var privacyAllowsAds = false
    private var interstitial: LPMInterstitialAd?
    private var isShowingAd = false
    private var completedRuns = 0
    private var lastPresentation: Date?
    private var retryAt: Date?

    nonisolated static var configured: Bool {
        Bundle.main.object(forInfoDictionaryKey: "CrashCarAdsEnabled") as? Bool == true &&
            ["LevelPlayAppKey", "LevelPlayInterstitialAdUnitID", "InMobiCMPPublisherCode"].allSatisfy {
                !(Bundle.main.object(forInfoDictionaryKey: $0) as? String ?? "").isEmpty
            }
    }

    func foreground() {
        guard Self.configured else { return }
        privacy.onChange = { [weak self] canServe in
            guard let self else { return }
            self.privacyAllowsAds = canServe
            if canServe {
                self.prepare()
            } else {
                self.interstitial = nil
                self.retryAt = nil
            }
        }
        privacy.prepare()
    }

    func finishedRun() {
        guard Self.configured else { return }
        completedRuns = min(completedRuns + 1, 3)
        prepare()
        guard privacyAllowsAds, !isShowingAd, completedRuns >= 3,
              lastPresentation.map({ Date().timeIntervalSince($0) >= 180 }) ?? true,
              let interstitial, interstitial.isAdReady(),
              let controller = CrashCarAppServices.rootController,
              controller.presentedViewController == nil else { return }
        isShowingAd = true
        interstitial.showAd(viewController: controller, placementName: nil)
    }

    func showPrivacy() {
        guard Self.configured, let controller = CrashCarAppServices.rootController,
              controller.presentedViewController == nil else { return }
        let alert = UIAlertController(
            title: "Ad privacy",
            message: "Ads may use activity and device information to select and measure ads. If you allow personalized ads here and allow tracking in Apple Settings, ad partners can personalize ads across apps and websites. You can change your choices at any time.",
            preferredStyle: .alert
        )
        alert.addAction(UIAlertAction(title: "Privacy choices", style: .default) { [weak self] _ in
            self?.privacy.reopen()
        })
        alert.addAction(UIAlertAction(title: "Apple Settings", style: .default) { _ in
            guard let url = URL(string: UIApplication.openSettingsURLString) else { return }
            UIApplication.shared.open(url)
        })
        alert.addAction(UIAlertAction(title: "Done", style: .cancel))
        controller.present(alert, animated: true)
    }

    private func prepare() {
        guard privacyAllowsAds, UIApplication.shared.applicationState == .active, !isShowingAd else { return }
        if initialized {
            if interstitial == nil && (retryAt.map { $0 <= Date() } ?? true) { loadInterstitial() }
            return
        }
        guard !initializing, retryAt.map({ $0 <= Date() }) ?? true,
              let key = Bundle.main.object(forInfoDictionaryKey: "LevelPlayAppKey") as? String else { return }
        initializing = true
        LevelPlay.initWith(LPMInitRequestBuilder(appKey: key).build()) { [weak self] _, error in
            Task { @MainActor in
                guard let self else { return }
                self.initializing = false
                self.initialized = error == nil
                if self.initialized {
                    self.prepare()
                } else {
                    self.retryAt = Date().addingTimeInterval(60)
                }
            }
        }
    }

    private func loadInterstitial() {
        guard let id = Bundle.main.object(forInfoDictionaryKey: "LevelPlayInterstitialAdUnitID") as? String else { return }
        retryAt = nil
        let ad = LPMInterstitialAd(adUnitId: id)
        ad.setDelegate(self)
        interstitial = ad
        ad.loadAd()
    }

    nonisolated func didLoadAd(with adInfo: LPMAdInfo) {}
    nonisolated func didChangeAdInfo(_ adInfo: LPMAdInfo) {}
    nonisolated func didClickAd(with adInfo: LPMAdInfo) {}

    nonisolated func didDisplayAd(with adInfo: LPMAdInfo) {
        Task { @MainActor [weak self] in
            self?.completedRuns = 0
            self?.lastPresentation = Date()
        }
    }

    nonisolated func didFailToLoadAd(withAdUnitId adUnitId: String, error: Error) {
        Task { @MainActor [weak self] in self?.scheduleReload() }
    }

    nonisolated func didFailToDisplayAd(with adInfo: LPMAdInfo, error: Error) {
        Task { @MainActor [weak self] in self?.scheduleReload() }
    }

    nonisolated func didCloseAd(with adInfo: LPMAdInfo) {
        Task { @MainActor [weak self] in
            guard let self else { return }
            self.isShowingAd = false
            self.interstitial = nil
            self.prepare()
        }
    }

    private func scheduleReload() {
        isShowingAd = false
        interstitial = nil
        retryAt = Date().addingTimeInterval(60)
    }
}
