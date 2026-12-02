import UIKit

@MainActor
final class CrashCarAppServices: NSObject {
    static let shared = CrashCarAppServices()

    let ads = CrashCarAds()
    private let update = CrashCarForceUpdate()
    private var started = false

    static var rootController: UIViewController? {
        UIApplication.shared.connectedScenes
            .compactMap { $0 as? UIWindowScene }
            .first { $0.activationState == .foregroundActive }?
            .windows.first(where: \.isKeyWindow)?.rootViewController
            ?? UIApplication.shared.windows.first(where: \.isKeyWindow)?.rootViewController
    }

    func start() {
        guard !started else { return }
        started = true
        NotificationCenter.default.addObserver(self, selector: #selector(foreground),
            name: UIApplication.didBecomeActiveNotification, object: nil)
        foreground()
    }

    @objc private func foreground() {
        guard UIApplication.shared.applicationState == .active else { return }
        ads.foreground()
        update.foreground()
    }

    func showAssetCredits() {
        guard let controller = Self.rootController, controller.presentedViewController == nil,
              let url = Bundle.main.url(forResource: "THIRD_PARTY_NOTICES", withExtension: "md"),
              let notices = try? String(contentsOf: url, encoding: .utf8) else { return }
        let page = UIViewController()
        page.title = "Asset credits"
        page.view.backgroundColor = .systemBackground
        let text = UITextView()
        text.translatesAutoresizingMaskIntoConstraints = false
        text.isEditable = false
        text.dataDetectorTypes = .link
        text.adjustsFontForContentSizeCategory = true
        text.font = .preferredFont(forTextStyle: .body)
        text.textContainerInset = UIEdgeInsets(top: 20, left: 16, bottom: 20, right: 16)
        text.text = notices.replacingOccurrences(of: "## ", with: "").replacingOccurrences(of: "**", with: "")
        page.view.addSubview(text)
        NSLayoutConstraint.activate([
            text.leadingAnchor.constraint(equalTo: page.view.safeAreaLayoutGuide.leadingAnchor),
            text.trailingAnchor.constraint(equalTo: page.view.safeAreaLayoutGuide.trailingAnchor),
            text.topAnchor.constraint(equalTo: page.view.safeAreaLayoutGuide.topAnchor),
            text.bottomAnchor.constraint(equalTo: page.view.safeAreaLayoutGuide.bottomAnchor)
        ])
        page.navigationItem.rightBarButtonItem = UIBarButtonItem(systemItem: .done, primaryAction: UIAction { [weak page] _ in
            page?.dismiss(animated: true)
        })
        let sheet = UINavigationController(rootViewController: page)
        sheet.modalPresentationStyle = .formSheet
        controller.present(sheet, animated: true)
    }

    func reportAd() {
        guard let controller = Self.rootController, controller.presentedViewController == nil,
              let support = Bundle.main.object(forInfoDictionaryKey: "CrashCarAdSupportEmail") as? String else { return }
        let message = "Include the advertiser or product, why the ad was inappropriate, and approximately when you saw it. You can attach a screenshot if you have one."
        let alert = UIAlertController(title: "Report an ad", message: message, preferredStyle: .alert)
        alert.addAction(UIAlertAction(title: "Open email", style: .default) { _ in
            var link = URLComponents()
            link.scheme = "mailto"
            link.path = support
            link.queryItems = [URLQueryItem(name: "subject", value: "Crash Car: Elysian ad report")]
            guard let url = link.url else { return }
            UIApplication.shared.open(url) { opened in
                guard !opened else { return }
                let error = UIAlertController(title: "Email an ad report", message: support, preferredStyle: .alert)
                error.addAction(UIAlertAction(title: "Done", style: .cancel))
                Self.rootController?.present(error, animated: true)
            }
        })
        alert.addAction(UIAlertAction(title: "Cancel", style: .cancel))
        controller.present(alert, animated: true)
    }
}

@_cdecl("CrashCarInitializeAppServices")
func initializeAppServices() {
    DispatchQueue.main.async { CrashCarAppServices.shared.start() }
}

@_cdecl("CrashCarAdControlsAvailable")
func adControlsAvailable() -> Int32 {
    CrashCarAds.configured ? 1 : 0
}

@_cdecl("CrashCarOpenAdPrivacy")
func openAdPrivacy() {
    DispatchQueue.main.async { CrashCarAppServices.shared.ads.showPrivacy() }
}

@_cdecl("CrashCarOpenAssetCredits")
func openAssetCredits() {
    DispatchQueue.main.async { CrashCarAppServices.shared.showAssetCredits() }
}

@_cdecl("CrashCarReportAd")
func reportAd() {
    DispatchQueue.main.async { CrashCarAppServices.shared.reportAd() }
}

@_cdecl("CrashCarFinishedRun")
func finishedRun() {
    DispatchQueue.main.async { CrashCarAppServices.shared.ads.finishedRun() }
}
