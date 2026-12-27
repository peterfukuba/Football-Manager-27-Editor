namespace Fm27Editor.App;

public static partial class Loc
{
    static partial void RegisterShell(Dictionary<string, string> m)
    {
        m["Universal search: player, club, stadium, award or ID…"] = "Tìm kiếm tổng hợp…";
        m["Injuries"] = "Chấn thương";
        m["Search injury..."] = "Tìm chấn thương...";

        // Top toolbar & chrome (AppShell.cs)
        m["Reload active tab (Ctrl+R)"] = "Tải lại tab hiện tại (Ctrl+R)";
        m["Search"] = "Tìm kiếm";
        m["Search anything — players, clubs, staff, nations, competitions, stadiums, awards, referees, cities"] =
            "Tìm bất kỳ thứ gì — cầu thủ, CLB, nhân viên, quốc gia, giải đấu, sân vận động, giải thưởng, trọng tài, thành phố";
        m["Advanced Search"] = "Tìm kiếm nâng cao";
        m["Save changes on current page (Ctrl+S)"] = "Lưu thay đổi ở trang hiện tại (Ctrl+S)";
        m["Reload current screen (Ctrl+R)"] = "Tải lại màn hình hiện tại (Ctrl+R)";
        m["Mass Edit (Ctrl+M)"] = "Chỉnh sửa hàng loạt (Ctrl+M)";
        m["Edit History"] = "Lịch sử chỉnh sửa";
        m["Gameplay Tools (Wonderkid Academy & Development Speed)"] = "Công cụ trong game (Học viện Thần đồng & Tốc độ phát triển)";
        m["Your Manager"] = "HLV của bạn";
        m["No player-controlled manager is currently managing a team."] = "Hiện không có HLV người chơi nào đang dẫn đội.";
        m["Squad Rules"] = "Quy định đội hình";
        m["Squad Registration Anytime"] = "Đăng ký đội hình bất cứ lúc nào";
        m["Squad Numbers Anytime"] = "Đổi số áo bất cứ lúc nào";
        m["On"] = "Bật";
        m["Off"] = "Tắt";
        m["The club's manager changed since the squad rules were read."] = "CLB đã đổi HLV kể từ lúc đọc quy định đội hình.";
        m["Freezer (locked values)"] = "Đóng băng giá trị (các mục đang khóa)";
        m["Load Game"] = "Tải dữ liệu Game";
        m["View on GitHub — {0}"] = "Xem trên GitHub — {0}";
        m["Close current tab (Ctrl+W)"] = "Đóng tab hiện tại (Ctrl+W)";
        m["Toggle between Dark and Light mode"] = "Chuyển giao diện Tối / Sáng";
        m["No unsaved changes"] = "Không có thay đổi chưa lưu";
        m["Loading search index…"] = "Đang tải danh mục tìm kiếm…";
        m["Reading search lists… ({0} / 8)"] = "Đang đọc danh sách tìm kiếm… ({0} / 8)";
        m["{0} · Free agent"] = "{0} · Cầu thủ tự do";
        m["Rep {0}"] = "Danh tiếng {0}";
        m["Player data changed since it was read; press Load Game to reload."] =
            "Dữ liệu cầu thủ đã thay đổi từ lúc đọc; nhấn Tải dữ liệu Game để đọc lại.";
        m["Freezer unavailable: {0}"] = "Đóng băng không khả dụng: {0}";
        m["Freezer stopped: {0}"] = "Đóng băng đã dừng: {0}";
        m["Club screen unavailable"] = "Màn hình CLB không khả dụng";
        m["Nation screen unavailable"] = "Màn hình Quốc gia không khả dụng";
        m["Competition screen unavailable"] = "Màn hình Giải đấu không khả dụng";
        m["Save Changes"] = "Lưu thay đổi";
        m["Save {0}"] = "Lưu {0}";
        m["Save contract"] = "Lưu hợp đồng";
        m["Save loan"] = "Lưu hợp đồng mượn";

        // Unified Search overlay
        m["Type to search players, clubs, nations, competitions, staff, stadiums…"] =
            "Nhập để tìm cầu thủ, CLB, quốc gia, giải đấu, nhân viên, sân vận động…";
        m["Close"] = "Đóng";
        m["All categories"] = "Tất cả danh mục";
        m["Only {0}"] = "Chỉ {0}";
        m["Results"] = "Kết quả";
        m["{0:N0} result(s) for \"{1}\""] = "{0:N0} kết quả cho \"{1}\"";
        m["{0:N0} in {1}"] = "{0:N0} trong {1}";
        m["Type at least 1 character to search across the loaded game"] =
            "Nhập ít nhất 1 ký tự để tìm trên toàn bộ dữ liệu game đang mở";
        m["No matches for \"{0}\""] = "Không tìm thấy kết quả cho \"{0}\"";
        m["Matches"] = "Kết quả khớp";
        m["Showing {0:N0} of {1:N0} matches — narrow with more characters or click All categories above"] =
            "Đang hiển thị {0:N0} / {1:N0} kết quả — nhập thêm ký tự hoặc bấm Tất cả danh mục ở trên";

        // Module bar & entity screen labels
        m["Staff"] = "Nhân sự";
        m["Clubs"] = "Câu lạc bộ";
        m["Nations"] = "Quốc gia";
        m["Stadiums"] = "Sân vận động";
        m["Competitions"] = "Giải đấu";
        m["Awards"] = "Giải thưởng";
        m["Referees"] = "Trọng tài";
        m["Agents"] = "Người đại diện";
        m["Cities"] = "Thành phố";
        m["Injury Types"] = "Loại chấn thương";

        // Kind pills / EntityScreen (EntityScreen.cs)
        m["Player"] = "Cầu thủ";
        m["Nation"] = "Quốc gia";
        m["Competition"] = "Giải đấu";
        m["Stadium"] = "Sân vận động";
        m["Award"] = "Giải thưởng";
        m["Referee"] = "Trọng tài";
        m["Agent"] = "Người đại diện";
        m["agent"] = "người đại diện";
        m["agents"] = "người đại diện";
        m["Search agent or ID..."] = "Tìm người đại diện hoặc ID...";
        m["Agent Attributes"] = "Chỉ số người đại diện";
        m["Fee Demands"] = "Đòi hỏi phí lót tay";
        m["Willingness to Tout"] = "Sẵn sàng chào mời";
        m["Player Ownership"] = "Tầm ảnh hưởng cầu thủ";
        m["Base Nation"] = "Quốc gia hoạt động";
        m["Clients"] = "Thân chủ";
        m["{0:N0} clients"] = "{0:N0} thân chủ";
        m["Choose agent"] = "Chọn người đại diện";
        m["First Name"] = "Tên";
        m["Last Name"] = "Họ";
        m["Common Name"] = "Tên thường gọi";
        m["Choose first name"] = "Chọn tên";
        m["Choose last name"] = "Chọn họ";
        m["Choose common name"] = "Chọn tên thường gọi";
        m["Choose base nation"] = "Chọn quốc gia hoạt động";
        m["Date of Birth must be {0}"] = "Ngày sinh phải có dạng {0}";
        m["Agent unavailable"] = "Không tìm thấy người đại diện";
        m["The agent is no longer readable"] = "Không còn đọc được người đại diện";
        m["The agent changed while saving"] = "Dữ liệu người đại diện đã thay đổi khi lưu";
        m["Reading agents…"] = "Đang đọc người đại diện…";
        m["Connect to the game to search agents."] = "Kết nối với game để tìm người đại diện.";
        m["No agents match the filter."] = "Không có người đại diện nào khớp bộ lọc.";
        m["All Base Nations"] = "Tất cả quốc gia hoạt động";
        m["BASE NATION"] = "QUỐC GIA HOẠT ĐỘNG";
        m["CLIENTS"] = "THÂN CHỦ";
        m["AGE"] = "TUỔI";
        m["NATIONALITY"] = "QUỐC TỊCH";
        m["Attributes"] = "Chỉ số";
        m["Name or ID"] = "Tên hoặc ID";
        m["All {0:N0} agents"] = "Tất cả {0:N0} người đại diện";
        m["{0:N0} of {1:N0} agents shown ({2:N0} hidden)"] = "Hiển thị {0:N0} / {1:N0} người đại diện (ẩn {2:N0})";
        m["{0:N0} agents"] = "{0:N0} người đại diện";
        m["City"] = "Thành phố";
        m["Loading {0}…"] = "Đang tải {0}…";
        m["Reloaded {0}"] = "Đã tải lại {0}";
        m["{0:N0} {1}"] = "{0:N0} {1}";
        m["{0:N0} of {1:N0} {2}"] = "{0:N0} / {1:N0} {2}";
        m["{0:N0} of {1:N0} {2} shown ({3:N0} hidden by filter)"] = "{0:N0} / {1:N0} {2} hiển thị ({3:N0} bị ẩn bởi bộ lọc)";
        m["{0}: no longer readable"] = "{0}: không còn đọc được";
        m["{0} not loaded yet"] = "{0} chưa được tải";
        m["Saved {0}"] = "Đã lưu {0}";
        m["{0} updated, saved {1}"] = "{0} đã cập nhật, lưu {1}";
        m["Saved. Continue in FM to see updates."] = "Đã lưu. Nhấn Continue trong FM để thấy thay đổi.";
        m["Changes saved. Continue in FM to see updates."] = "Đã lưu thay đổi. Nhấn Continue trong FM để thấy cập nhật.";
        m["Saved {0} change(s). Continue in FM to see updates."] = "Đã lưu {0} thay đổi. Nhấn Continue trong FM để thấy cập nhật.";
        m["Some changes may have been saved. Failed to save {0}: {1}"] = "Một số thay đổi có thể đã được lưu. Lưu {0} thất bại: {1}";
        m["{0} saved. {1} Review remaining changes."] = "Đã lưu {0}. {1} Kiểm tra lại các thay đổi còn lại.";
        m["{0} saved. {1}"] = "Đã lưu {0}. {1}";
        m["{0} unsaved change(s)"] = "{0} thay đổi chưa lưu";

        // MainWindow filters, columns, sorting, presets, loading
        m["Search player name or ID..."] = "Tìm tên hoặc ID cầu thủ...";
        m["Reset"] = "Đặt lại";
        m["Clear"] = "Xóa";
        m["Men"] = "Nam";
        m["Women"] = "Nữ";
        m["All"] = "Tất cả";
        m["Gender filter"] = "Lọc theo giới tính";
        m["Favourites"] = "Yêu thích";
        m["All Clubs"] = "Tất cả CLB";
        m["All Nationalities"] = "Tất cả quốc tịch";
        m["All Leagues"] = "Tất cả giải đấu";
        m["Preset: None"] = "Bộ lọc mẫu: Không";
        m["Wonderkids (age <= 20, PA > 150)"] = "Thần đồng (tuổi <= 20, TN > 150)";
        m["Fast Striker"] = "Tiền đạo tốc độ";
        m["Playmaker"] = "Nhạc trưởng kiến thiết";
        m["Ball-Playing Defender"] = "Trung vệ chơi chân";
        m["Sweeper Keeper"] = "Thủ môn quét";
        m["Asking Price"] = "Giá yêu cầu";
        m["Sort: CA"] = "Sắp xếp: NLHT";
        m["Sort: PA"] = "Sắp xếp: TN";
        m["Sort: Age"] = "Sắp xếp: Tuổi";
        m["Sort: Name"] = "Sắp xếp: Tên";
        m["Sort: Club"] = "Sắp xếp: CLB";
        m["Sort: Nationality"] = "Sắp xếp: Quốc tịch";
        m["Sort: League"] = "Sắp xếp: Giải đấu";
        m["Attr: {0}"] = "Chỉ số: {0}";
        m["League: {0}"] = "Giải: {0}";
        m["Club: {0}"] = "CLB: {0}";
        m["Team: {0}"] = "Đội: {0}";
        m["Nation: {0}"] = "Quốc tịch: {0}";
        m["Free Player"] = "Cầu thủ tự do";
        m["Expired"] = "Đã hết hạn";
        m["Expiring in 6 Months"] = "Hết hạn trong 6 tháng";
        m["Expiring in 1 Year"] = "Hết hạn trong 1 năm";
        m["Preferred Moves"] = "Thói quen ưa thích";
        m["Pos: {0} {1}–{2}"] = "Vị trí: {0} {1}–{2}";
        m["Pos: {0} >= {1}"] = "Vị trí: {0} >= {1}";
        m["filter"] = "bộ lọc";
        m["{0} filter"] = "bộ lọc {0}";
        m["{0:N0} of {1:N0} {2} shown ({3:N0} hidden by {4})"] = "{0:N0} / {1:N0} {2} hiển thị ({3:N0} bị ẩn bởi {4})";
        m["0 players"] = "0 cầu thủ";
        m["{0} players"] = "{0} cầu thủ";
        m["1 player"] = "1 cầu thủ";
        m["{0} yrs"] = "{0} tuổi";
        m["Player no longer available; reloading"] = "Cầu thủ không còn khả dụng; đang tải lại";
        m["Connecting to the game…"] = "Đang kết nối tới game…";
        m["Connecting…"] = "Đang kết nối…";
        m["Reading players…"] = "Đang đọc cầu thủ…";
        m["Reading clubs and nations…"] = "Đang đọc CLB và quốc gia…";
        m["Reading search lists…"] = "Đang đọc danh sách tìm kiếm…";
        m["Reading career plans…"] = "Đang đọc kế hoạch sự nghiệp…";
        m["Reading…"] = "Đang đọc…";
        m["Loading game data"] = "Đang tải dữ liệu game";
        m["Loading game…"] = "Đang tải dữ liệu game…";

        // Player sections & pitch
        m["Information"] = "Thông tin";
        m["Positions"] = "Vị trí";
        m["Career Plans"] = "Kế hoạch sự nghiệp";
        m["Move to club"] = "Chuyển đến CLB";
        m["Swap Player"] = "Hoán đổi cầu thủ";
        m["Work Permit"] = "Giấy phép lao động";
        m["Promises"] = "Lời hứa";
        m["Unavailability"] = "Không thể thi đấu";
        m["Future Transfer"] = "Chuyển nhượng tương lai";
        m["Transfer Proposals"] = "Đề nghị chuyển nhượng";
        m["Injury"] = "Chấn thương";
        m["Languages"] = "Ngôn ngữ";
        m["Comparison"] = "So sánh";
        m["Clone Center"] = "Nhân bản cầu thủ";
        m["Swap National Call Up"] = "Hoán đổi triệu tập ĐTQG";
        m["Defensive"] = "Phòng ngự";
        m["Midfield & Attack"] = "Tiền vệ & Tấn công";
        m["Rating"] = "Đánh giá";
        m["Target"] = "Mục tiêu";
        m["Scheduled Matches"] = "Trận đã lên lịch";
        m["Apply to upcoming matches"] = "Áp cho các trận sắp tới";
        m["Scanning upcoming matches…"] = "Đang quét các trận sắp tới…";
        m["No upcoming scheduled matches found for this competition."] = "Không tìm thấy trận sắp tới nào đã lên lịch cho giải này.";
        m["All {0} upcoming match record(s) already use this substitution rule."] = "Tất cả {0} bản ghi trận sắp tới đã dùng sẵn luật thay người này.";
        m["Updated {0} upcoming match record(s). Continue in FM to see updates."] = "Đã cập nhật {0} bản ghi trận sắp tới. Tiếp tục trong FM để xem thay đổi.";
        m["Choose a concrete substitution rule (not Do Not Override) first."] = "Hãy chọn một luật thay người cụ thể (không phải Không ghi đè) trước.";
        m["Medal Rules"] = "Luật huy chương";
        m["Min Appearances for Medal"] = "Số trận tối thiểu nhận huy chương";
        m["Number of Medals"] = "Số lượng huy chương";
        m["Min appearances for medal: enter a whole number 0 to {0}"] = "Số trận tối thiểu nhận huy chương: nhập số nguyên từ 0 đến {0}";
        m["Number of medals: enter -1 (unlimited) or 0 to {0}"] = "Số lượng huy chương: nhập -1 (không giới hạn) hoặc từ 0 đến {0}";
        m["{0} saved freeze entry(s) were not found in this save and were skipped."] =
            "Đã bỏ qua {0} mục đóng băng đã lưu không còn tìm thấy trong save này.";
        m["Remove missing"] = "Xóa mục thiếu";
        m["Removed {0} missing freeze entry(s)"] = "Đã xóa {0} mục đóng băng không tồn tại";
        m["Ability"] = "Năng lực";
        m["Reputation"] = "Danh tiếng";
        m["Body"] = "Thể chất";
        m["Personality"] = "Tính cách";
        m["Technical"] = "Kỹ thuật";
        m["Mental"] = "Tinh thần";
        m["Physical"] = "Thể chất";
        m["Goalkeeping"] = "Thủ môn";
        m["Hidden"] = "Chỉ số ẩn";
        m["Home Reputation"] = "Danh tiếng trong nước";
        m["Current Reputation"] = "Danh tiếng hiện tại";
        m["World Reputation"] = "Danh tiếng thế giới";
        m["Height"] = "Chiều cao";
        m["Born"] = "Ngày sinh";
        m["Date of Birth"] = "Ngày sinh";

        // Full positions (PitchLayout & PlayerFields)
        m["Goalkeeper"] = "Thủ môn";
        m["Defender (Right)"] = "Hậu vệ (Phải)";
        m["Defender (Centre)"] = "Trung vệ (Giữa)";
        m["Defender (Left)"] = "Hậu vệ (Trái)";
        m["Wing-Back (Right)"] = "Hậu vệ cánh (Phải)";
        m["Defensive Midfielder"] = "Tiền vệ phòng ngự";
        m["Wing-Back (Left)"] = "Hậu vệ cánh (Trái)";
        m["Midfielder (Right)"] = "Tiền vệ (Phải)";
        m["Midfielder (Centre)"] = "Tiền vệ (Trung tâm)";
        m["Midfielder (Left)"] = "Tiền vệ (Trái)";
        m["Attacking Midfielder (Right)"] = "Tiền vệ tấn công (Phải)";
        m["Attacking Midfielder (Centre)"] = "Tiền vệ tấn công (Trung tâm)";
        m["Attacking Midfielder (Left)"] = "Tiền vệ tấn công (Trái)";
        m["Striker"] = "Tiền đạo cắm";
        m["Defender Left"] = "Hậu vệ trái";
        m["Defender Central"] = "Trung vệ";
        m["Defender Right"] = "Hậu vệ phải";
        m["Wing Back Left"] = "Hậu vệ cánh trái";
        m["Wing Back Right"] = "Hậu vệ cánh phải";
        m["Midfielder Left"] = "Tiền vệ trái";
        m["Midfielder Central"] = "Tiền vệ trung tâm";
        m["Midfielder Right"] = "Tiền vệ phải";
        m["Attacking Mid Left"] = "Tiền vệ tấn công trái";
        m["Attacking Mid Central"] = "Tiền vệ tấn công trung tâm";
        m["Attacking Mid Right"] = "Tiền vệ tấn công phải";

        // Dialogs & Edit History & Favorites & SaveWatcher & UserMessage
        m["OK"] = "Đồng ý";
        m["Confirm"] = "Xác nhận";
        m["Save"] = "Lưu";
        m["Discard"] = "Bỏ qua";
        m["Remove"] = "Gỡ bỏ";
        m["Search changes"] = "Tìm thay đổi";
        m["Clear history"] = "Xóa lịch sử";
        m["Undo all"] = "Hoàn tác tất cả";
        m["Undone"] = "Đã hoàn tác";
        m["Undo"] = "Hoàn tác";
        m["Nothing to undo"] = "Không có gì để hoàn tác";
        m["Undo all {0:N0} change(s) in the history?"] = "Hoàn tác toàn bộ {0:N0} thay đổi trong lịch sử?";
        m["Undo all: {0:N0} restored"] = "Hoàn tác tất cả: đã khôi phục {0:N0}";
        m["Undo all: {0:N0} restored, {1:N0} refused (the game changed them since)"] =
            "Hoàn tác tất cả: khôi phục {0:N0}, từ chối {1:N0} (game đã thay đổi giá trị sau đó)";
        m["{0:N0} change(s) in {1} save(s)"] = "{0:N0} thay đổi trong {1} lần lưu";
        m["{0} · {1:N0} change(s)"] = "{0} · {1:N0} thay đổi";
        m["Undo {0} ({1}): {2} restored"] = "Hoàn tác {0} ({1}): đã khôi phục {2}";
        m["Undo {0} ({1}): {2} restored, {3} refused ({4})"] = "Hoàn tác {0} ({1}): khôi phục {2}, từ chối {3} ({4})";
        m["… {0:N0} more; Undo all restores every one"] = "… còn {0:N0} mục nữa; Hoàn tác tất cả sẽ khôi phục toàn bộ";
        m["Restored {0} to {1}"] = "Đã khôi phục {0} về {1}";
        m["Cannot undo {0}: {1}"] = "Không thể hoàn tác {0}: {1}";
        m["Page save"] = "Lưu trang";
        m["Other"] = "Khác";
        m["Edits"] = "Chỉnh sửa";
        m["Edit"] = "Sửa";

        m["Type the name to search"] = "Nhập tên để tìm kiếm";
        m["Advanced Search Results - {0:N0} {1}"] = "Kết quả Tìm kiếm nâng cao - {0:N0} {1}";
        m["staff"] = "nhân sự";
        m["clubs"] = "CLB";
        m["{0:N0} of {1:N0} {2} shown ({3:N0} hidden{4})"] = "{0:N0} / {1:N0} {2} hiển thị ({3:N0} bị ẩn{4})";
        m["Job"] = "Chức vụ";
        m["ID"] = "ID";

        m["Force Accept Transfer"] = "Ép chấp nhận chuyển nhượng";
        m["Clubs accept transfer offers made by the club you manage. Works while active without affecting offers made by AI clubs."] =
            "Các CLB tự động chấp nhận đề nghị mua cầu thủ do CLB bạn quản lý gửi tới. Chỉ áp dụng khi bật, không ảnh hưởng các đề nghị của AI.";
        m["This hook is verified only for x64 Windows game builds; it is disabled on this architecture."] =
            "Tính năng này chỉ hỗ trợ bản game Windows x64; tạm tắt trên kiến trúc hiện tại.";
        m["Not installed · no managed club found"] = "Chưa cài · không tìm thấy CLB đang dẫn";
        m["Not installed · managed clubs: {0}"] = "Chưa cài · CLB đang dẫn: {0}";
        m["{0} · offers seen {1} · accepted {2} · clubs: {3}"] = "{0} · đã kiểm tra {1} · đã ép nhận {2} · CLB: {3}";
        m["none"] = "không có";
        m["No managed club found in the loaded save."] = "Không tìm thấy CLB do người chơi quản lý trong save đang mở.";
        m["Force Accept Transfer enabled."] = "Đã bật Ép chấp nhận chuyển nhượng.";
        m["Force Accept Transfer turned off."] = "Đã tắt Ép chấp nhận chuyển nhượng.";
        m["Force Accept Transfer removed."] = "Đã gỡ hook Ép chấp nhận chuyển nhượng.";

        m["Unsaved changes"] = "Thay đổi chưa được lưu";
        m["This page has changes that are not saved yet. Save them, discard them, or stay on the tab."] =
            "Trang này có thay đổi chưa lưu. Bạn muốn lưu, bỏ qua hay ở lại tab này?";

        m["Report a problem"] = "Báo cáo lỗi";
        m["What happened? What were you doing?"] = "Điều gì đã xảy ra? Bạn đang thao tác gì?";
        m["Create report"] = "Tạo báo cáo";
        m["Open folder"] = "Mở thư mục";
        m["No log is available for this run."] = "Không có nhật ký cho phiên chạy này.";

        m["Update available"] = "Có bản cập nhật mới";
        m["Version {0} is out. Update now downloads it, closes the editor and opens the new version. Changes you have not saved yet are lost; anything running in the game (Development Speed, Wonderkid Academy) keeps running."] =
            "Phiên bản {0} đã ra mắt. Cập nhật ngay sẽ tải xuống, đóng trình chỉnh sửa và mở bản mới. Các thay đổi chưa lưu sẽ mất; các tính năng đang chạy trong game (Tốc độ phát triển, Học viện Thần đồng) vẫn giữ nguyên.";
        m["Later"] = "Để sau";
        m["Update now"] = "Cập nhật ngay";
        m["Downloading {0}…"] = "Đang tải {0}…";
        m["Update failed: {0}"] = "Cập nhật thất bại: {0}";
        m["Update failed"] = "Cập nhật thất bại";
        m["The update could not be installed ({0}). This version is unchanged. You can download {1} from GitHub instead."] =
            "Không thể cài bản cập nhật ({0}). Phiên bản hiện tại giữ nguyên. Bạn có thể tải {1} từ GitHub.";
        m["Open GitHub"] = "Mở GitHub";
        m["Version {0} is out. This copy cannot replace itself, so Update now opens the download page for it."] = "Đã có phiên bản {0}. Bản này không tự thay thế được, nên Cập nhật ngay sẽ mở trang tải phiên bản đó.";
        m["The update could not be installed ({0}). This version is unchanged. You can download {1} yourself instead."] = "Không cài được bản cập nhật ({0}). Phiên bản hiện tại vẫn giữ nguyên. Bạn có thể tự tải {1}.";
        m["Download manually"] = "Tải thủ công";
        m["Updating to {0}"] = "Đang cập nhật lên {0}";
        m["Downloading {0}… {1:0.0} / {2:0.0} MB"] = "Đang tải {0}… {1:0.0} / {2:0.0} MB";
        m["Downloading {0}… {1:0.0} MB"] = "Đang tải {0}… {1:0.0} MB";
        m["Installing the new version…"] = "Đang cài phiên bản mới…";
        m["Opening the new version…"] = "Đang mở phiên bản mới…";
        m["Update cancelled. This version is unchanged."] = "Đã huỷ cập nhật. Phiên bản hiện tại vẫn giữ nguyên.";
        m["Version {0} is out on GitHub. Download the latest release from the release page."] =
            "Phiên bản {0} đã có trên GitHub. Hãy tải bản mới nhất từ trang phát hành.";
        m["Could not open the browser: {0}"] = "Không thể mở trình duyệt: {0}";

        m["No favourites yet. Star a player on his page."] = "Chưa có cầu thủ yêu thích. Hãy gắn sao cầu thủ ở trang chi tiết.";
        m["Player no longer readable"] = "Cầu thủ không còn đọc được";
        m["Nothing to reload here"] = "Không có gì để tải lại ở đây";

        m["The game has no save loaded"] = "Game chưa tải file save nào";
        m["A save was loaded in the game"] = "Một file save đã được tải trong game";
        m["Load Game to refresh this tab."] = "Bấm Load Game để tải lại tab này.";
        m["This item is unavailable in the loaded save."] = "Mục này không có trong save đang mở.";
        m["Move tab left"] = "Chuyển tab sang trái";
        m["Move tab right"] = "Chuyển tab sang phải";
        m["A different save was loaded in the game"] = "Một file save khác đã được tải trong game";
        m["Press Load Game to read the new save"] = "Nhấn Tải dữ liệu Game để đọc file save mới";
        m["No save is loaded in the game yet"] = "Chưa có file save nào được tải trong game";
        m["Save not loaded"] = "Chưa tải file save";

        // macOS plugin setup (MacPluginSetupView.cs)
        m["Set up the editor plugin"] = "Cài plugin của editor";
        m["This Mac has System Integrity Protection (SIP) on. To read and edit Football Manager 27 without turning SIP off, the editor needs its plugin in the game. You only do this once."] =
            "Máy Mac này đang bật System Integrity Protection (SIP). Để editor đọc và sửa Football Manager 27 mà không phải tắt SIP, cần cài plugin của editor vào game. Bạn chỉ cần làm việc này một lần.";
        m["Quit Football Manager 27."] = "Thoát Football Manager 27.";
        m["Quit Steam completely (Steam menu > Quit Steam)."] = "Thoát hẳn Steam (menu Steam > Quit Steam).";
        m["Select Set up. The editor adds its plugin to the game's Steam launch options; the game's files are not changed."] =
            "Chọn Cài đặt. Editor sẽ thêm plugin vào Launch Options của game trên Steam; file của game không bị thay đổi.";
        m["Start Steam, play Football Manager 27, load your save, then select Load Game."] = "Mở Steam, chơi Football Manager 27, tải save rồi chọn Tải dữ liệu Game.";
        m["The editor cannot read the game until the plugin is set up."] = "Editor không thể đọc game cho tới khi cài xong plugin.";
        m["Football Manager 27: running, quit it"] = "Football Manager 27: đang chạy, hãy thoát game";
        m["Football Manager 27: closed"] = "Football Manager 27: đã thoát";
        m["Steam: running, quit it"] = "Steam: đang chạy, hãy thoát Steam";
        m["Steam: closed"] = "Steam: đã thoát";
        m["Set up"] = "Cài đặt";
        m["Restart Football Manager 27"] = "Mở lại Football Manager 27";
        m["The plugin is set up, but this game was started without it. Quit Football Manager 27, start it again from Steam, load your save, then select Load Game."] =
            "Plugin đã được cài, nhưng game này được mở trước khi có plugin. Hãy thoát Football Manager 27, mở lại từ Steam, tải save rồi chọn Tải dữ liệu Game.";
        m["Plugin set up"] = "Đã cài plugin";
        m["Steam is still running: it rewrites its settings when it quits"] = "Steam vẫn đang chạy. Hãy thoát Steam để ứng dụng không ghi đè cài đặt plugin.";
        m["The editor's plugin is missing from the app"] = "Không tìm thấy plugin trong gói cài đặt của trình chỉnh sửa.";
        m["Start Football Manager from Steam once, quit it, then set up again"] = "Mở Football Manager từ Steam một lần, sau đó thoát game và thử cài đặt lại.";
        m["Football Manager 27 is not in this Steam account's settings"] = "Không tìm thấy Football Manager 27 trong cài đặt của tài khoản Steam này.";
        m["Steam's settings file ends inside a string"] = "Tệp cài đặt Steam bị thiếu phần cuối của một chuỗi văn bản.";
        m["Steam's settings file has an unclosed block"] = "Tệp cài đặt Steam có một khối dữ liệu chưa được đóng.";
        m["This game version ({0}) is supported, but no save is loaded yet. Load your save in the game, save it without exiting, then press Load Game again."] =
            "Phiên bản game ({0}) được hỗ trợ, nhưng chưa có file save nào được tải. Hãy mở save trong game, lưu lại không cần thoát, rồi nhấn Tải dữ liệu Game.";
        m["Development speed: removed {0} stale player row(s)."] = "Tốc độ phát triển: đã gỡ {0} cầu thủ cũ không còn hiệu lực.";
        m["Development speed cleanup failed: {0}"] = "Dọn dẹp tốc độ phát triển thất bại: {0}";
        m["Force Board Request switched off"] = "Đã tắt Buộc duyệt yêu cầu ban lãnh đạo";
        m["A save was loaded, so Force Board Request was switched off. You can turn it on again in Gameplay Tools."] = "Đã nạp bản lưu nên tính năng Buộc duyệt yêu cầu ban lãnh đạo đã tắt. Bạn có thể bật lại trong Công cụ trong game.";
        m["Wonderkid Academy switched off"] = "Học viện Thần đồng đã tắt";
        m["A save was loaded, so Wonderkid Academy was switched off. Your settings are kept. You can turn it on again in Gameplay Tools."] =
            "Một save vừa được tải, nên Học viện Thần đồng đã tự tắt. Cài đặt của bạn vẫn được giữ: hãy bật lại trong Công cụ trong game nếu muốn dùng cho save này.";
        m["Wonderkid Academy could not be switched off: {0}"] = "Không thể tắt Học viện Thần đồng: {0}";

        // Connection & errors
        m["Disconnected"] = "Chưa kết nối";
        m["Football Manager 27 (fm.exe) is not running"] = "Football Manager 27 (fm.exe) chưa chạy";
        m["game_plugin.dll is not loaded yet"] = "game_plugin.dll chưa được tải vào game";
        // macOS process discovery (MacProcessDiscovery)
        m["Football Manager 27 is not running"] = "Football Manager 27 chưa chạy";
        m["game_plugin is not loaded yet"] = "game_plugin chưa được tải vào game";
        m["A different save is loaded in the game. Press Load Game first."] = "Game đã tải một file save khác. Hãy nhấn Tải dữ liệu Game trước.";
        m["This game version is not supported"] = "Phiên bản game này không được hỗ trợ";
        m["Discover new build"] = "Quét bản game mới";
        m["Verify & Unlock"] = "Kiểm định & Mở khóa";
        m["Scan running FM27 memory for the new patch's offsets. Saved profiles always start in Read-Only mode until verified."] =
            "Quét bộ nhớ FM27 đang chạy để tìm offset của bản cập nhật mới. Profile lưu ra luôn ở chế độ Chỉ đọc cho tới khi được kiểm định.";
        m["Ready to scan."] = "Sẵn sàng quét.";
        m["Discovery Results"] = "Kết quả quét";
        m["Scan Now"] = "Quét ngay";
        m["Connect (Read-Only)"] = "Kết nối (Chỉ đọc)";
        m["Scanning game binary (~30s)…"] = "Đang quét file nhị phân game (~30 giây)…";
        m["Saved {0} ({1} PASS, {2} WARN, {3} MANUAL) · Read-Only."] = "Đã lưu {0} ({1} PASS, {2} WARN, {3} MANUAL) · Chỉ đọc.";
        m["Discovery cancelled."] = "Đã hủy quét bản mới.";
        m["Runs read checks, write round-trips (restoring original values), and negative self-tests. Use a throwaway save before unlocking writes."] =
            "Chạy kiểm tra đọc, thử ghi khứ hồi (tự hoàn trả giá trị cũ), và kiểm tra tự loại lỗi. Hãy dùng file save nháp trước khi mở khóa ghi.";
        m["Use a throwaway save. The first step writes test data. Reload the original save without saving these changes, even after cancellation."] =
            "Dùng bản lưu thử. Bước đầu sẽ ghi dữ liệu thử nghiệm. Hãy tải lại bản gốc mà không lưu thay đổi, kể cả khi hủy.";
        m["Human managers"] = "HLV do người chơi điều khiển";
        m["Run checks"] = "Chạy kiểm tra";
        m["Enter the player, staff and human manager counts from the game."] = "Nhập số cầu thủ, nhân sự và HLV do người chơi điều khiển theo số liệu trong game.";
        m["Run write tests on this throwaway save?"] = "Thử ghi trên bản lưu thử này?";
        m["Verification incomplete. The profile remains read-only."] = "Chưa đạt kiểm định. Hồ sơ vẫn ở chế độ chỉ đọc.";
        m["In FM press Continue, then Load Game without saving. Return here to verify the reload."] = "Trong FM, bấm Continue rồi Load Game mà không lưu. Quay lại đây để xác nhận đã tải lại.";
        m["Verify reload & unlock"] = "Kiểm tra tải lại và mở khóa";
        m["Stopping after the current check…"] = "Đang dừng sau bước kiểm tra hiện tại…";
        m["The profile changed. Reconnect before verifying."] = "Hồ sơ đã thay đổi. Hãy kết nối lại trước khi kiểm tra.";
        m["Verification passed and writes were unlocked for this build."] = "Đã kiểm định và mở quyền ghi cho phiên bản này.";
        m["Undoing mass edit…"] = "Đang hoàn tác sửa hàng loạt…";
        m["Undo cancelled."] = "Đã hủy hoàn tác.";
        m["Restored {0:N0} value(s). Continue in FM to see updates."] = "Đã khôi phục {0:N0} giá trị. Bấm Continue trong FM để xem cập nhật.";
        m["{0:N0} row(s) not applied"] = "Còn {0:N0} dòng chưa áp dụng";
        m["Stopped. {0:N0} value(s) written, {1:N0} row(s) remaining. Continue in FM to see updates."] = "Đã dừng. Đã ghi {0:N0} giá trị, còn {1:N0} dòng. Bấm Continue trong FM để xem cập nhật.";
        m["Apply {0} to {1} and change {2:N0} of {3:N0} upcoming matches?"] = "Áp dụng {0} cho {1} và thay đổi {2:N0} trong {3:N0} trận sắp tới?";
        m["Keep {1} unchanged and apply {0} to {2:N0} of {3:N0} upcoming matches?"] = "Giữ nguyên {1} và áp dụng {0} cho {2:N0} trong {3:N0} trận sắp tới?";
        m["Verification Gate"] = "Cổng kiểm định";
        m["Running verification checks…"] = "Đang chạy các bước kiểm định…";
        m["Verification cancelled."] = "Đã hủy kiểm định.";
        m["Done"] = "Xong";
        m["Key"] = "Khóa";
        m["Result"] = "Kết quả";
        m["Check"] = "Kiểm tra";
        m["Detail"] = "Chi tiết";
        m["Some clause fields may have been saved. Reload before retrying."] = "Một số trường điều khoản có thể đã được lưu. Hãy tải lại trước khi thử lại.";
        m["Player data changed in game; reloaded"] = "Dữ liệu cầu thủ trong game đã thay đổi; đã tải lại";
        m["Couldn't access game data. Check that a save is loaded and retry."] = "Không thể truy cập dữ liệu game. Hãy kiểm tra file save đã mở chưa rồi thử lại.";
        m["Value is outside the allowed range"] = "Giá trị nằm ngoài phạm vi cho phép";
        m["Windows error {0}: {1}"] = "Lỗi Windows {0}: {1}";
    }
}
