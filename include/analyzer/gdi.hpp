#pragma once
#include "analyzer/capture.hpp"
#include "analyzer/windows.hpp"

namespace analyzer {

// P02.03: explicitly select one source. Never switch to the desktop implicitly.
enum class GdiSource { print_window, desktop };

class GdiCaptureBackend final : public CaptureBackend {
public:
    GdiCaptureBackend(WindowHandle window, GdiSource source);
    [[nodiscard]] std::string_view name() const noexcept override;
    [[nodiscard]] std::expected<ClientSize, CaptureError> client_size() override;
    [[nodiscard]] std::expected<OwnedFrame, CaptureError> grab(const Region& region) override;

private:
    WindowHandle window_;
    GdiSource source_;
    std::uint32_t pid_ = 0;
    std::uint64_t last_id_ = 0;
};

} // namespace analyzer
