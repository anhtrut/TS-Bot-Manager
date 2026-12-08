import os
import re
import sys
import subprocess
import threading
import time
import ctypes
from ctypes import wintypes
import tkinter as tk
from tkinter import ttk, filedialog, messagebox

# Bật nhận diện DPI chuẩn của Windows để tính kích thước pixel chính xác (1920x1080 thật)
try:
    ctypes.windll.user32.SetProcessDPIAware()
except Exception:
    pass

user32 = ctypes.windll.user32
SW_RESTORE = 9
HWND_TOP = 0
SWP_SHOWWINDOW = 0x0040


class AllaManagerApp:
    def __init__(self, root):
        self.root = root
        self.root.title("Bot Manager")
        self.root.geometry("480x525")
        self.root.resizable(False, False)

        self.is_launching = False
        self.stop_flag = False
        self.exe_path = tk.StringVar()

        self._build_ui()
        threading.Thread(target=self.auto_find_exe, daemon=True).start()

    def _get_app_base_dir(self):
        # Lấy đúng thư mục chứa file .exe sau khi đóng gói bằng PyInstaller
        if getattr(sys, "frozen", False):
            return os.path.dirname(sys.executable)
        return os.path.dirname(os.path.abspath(__file__))

    def _build_ui(self):
        pad_opts = {"padx": 12, "pady": 6}

        # --- KHUNG 1: ĐƯỜNG DẪN FILE ---
        frame_path = ttk.LabelFrame(self.root, text="1. Đường dẫn AllaLauncher.exe", padding=10)
        frame_path.pack(fill="x", **pad_opts)

        entry_path = ttk.Entry(frame_path, textvariable=self.exe_path, width=50)
        entry_path.pack(side="left", fill="x", expand=True, padx=(0, 6))

        ttk.Button(frame_path, text="Chọn...", width=8, command=self.browse_exe).pack(side="right")

        # --- KHUNG 2: MỞ CỬA SỔ HÀNG LOẠT ---
        frame_launch = ttk.LabelFrame(self.root, text="2. Khởi động hàng loạt", padding=10)
        frame_launch.pack(fill="x", **pad_opts)

        row1 = ttk.Frame(frame_launch)
        row1.pack(fill="x", pady=2)

        ttk.Label(row1, text="Số lượng cửa sổ:").pack(side="left")
        self.spin_count = ttk.Spinbox(row1, from_=1, to=50, width=6)
        self.spin_count.set(10)
        self.spin_count.pack(side="left", padx=(6, 20))

        ttk.Label(row1, text="Độ trễ mỗi lần (giây):").pack(side="left")
        self.spin_delay = ttk.Spinbox(row1, from_=1, to=60, width=6)
        self.spin_delay.set(5)
        self.spin_delay.pack(side="left", padx=6)

        row2 = ttk.Frame(frame_launch)
        row2.pack(fill="x", pady=(8, 0))

        self.btn_start = ttk.Button(row2, text="▶ Bắt đầu mở", command=self.start_launching)
        self.btn_start.pack(side="left", fill="x", expand=True, padx=(0, 5))

        self.btn_stop = ttk.Button(row2, text="⏹ Dừng", command=self.stop_launching, state="disabled")
        self.btn_stop.pack(side="right", fill="x", expand=True, padx=(5, 0))

        # --- KHUNG 3: KÍCH THƯỚC & XẾP CHỒNG ---
        frame_win = ttk.LabelFrame(self.root, text="3. Điều chỉnh kích thước & Sắp xếp cửa sổ (Alla Ai)", padding=10)
        frame_win.pack(fill="x", **pad_opts)

        row_size = ttk.Frame(frame_win)
        row_size.pack(fill="x", pady=2)

        ttk.Label(row_size, text="Tăng chiều ngang (+px):").pack(side="left")
        self.spin_add_w = ttk.Spinbox(row_size, from_=-1000, to=2000, width=6)
        self.spin_add_w.set(200)
        self.spin_add_w.pack(side="left", padx=(6, 15))

        ttk.Label(row_size, text="Tăng chiều dọc (+px):").pack(side="left")
        self.spin_add_h = ttk.Spinbox(row_size, from_=-1000, to=2000, width=6)
        self.spin_add_h.set(200)
        self.spin_add_h.pack(side="left", padx=6)

        row_step = ttk.Frame(frame_win)
        row_step.pack(fill="x", pady=(6, 4))

        ttk.Label(row_step, text="Độ lệch xếp chồng X (px):").pack(side="left")
        self.spin_step_x = ttk.Spinbox(row_step, from_=5, to=150, width=5)
        self.spin_step_x.set(30)
        self.spin_step_x.pack(side="left", padx=(6, 15))

        ttk.Label(row_step, text="Độ lệch Y (px):").pack(side="left")
        self.spin_step_y = ttk.Spinbox(row_step, from_=5, to=150, width=5)
        self.spin_step_y.set(32)
        self.spin_step_y.pack(side="left", padx=6)

        row_default = ttk.Frame(frame_win)
        row_default.pack(fill="x", pady=(2, 4))

        ttk.Label(row_default, text="Kích thước mặc định (px):").pack(side="left")
        self.def_w_var = tk.StringVar(value="1920")
        self.def_h_var = tk.StringVar(value="1080")
        self.spin_def_w = ttk.Spinbox(row_default, from_=200, to=7680, width=6, textvariable=self.def_w_var)
        self.spin_def_w.pack(side="left", padx=(6, 4))

        ttk.Label(row_default, text="×").pack(side="left")
        self.spin_def_h = ttk.Spinbox(row_default, from_=150, to=4320, width=6, textvariable=self.def_h_var)
        self.spin_def_h.pack(side="left", padx=(4, 0))

        row_btns1 = ttk.Frame(frame_win)
        row_btns1.pack(fill="x", pady=(8, 4))

        ttk.Button(
            row_btns1,
            text="⤢ Tăng kích thước & Xếp chồng",
            command=lambda: self.arrange_windows(mode="add")
        ).pack(side="left", fill="x", expand=True, padx=(0, 5))

        ttk.Button(
            row_btns1,
            text="❐ Chỉ xếp chồng (Giữ cỡ)",
            command=lambda: self.arrange_windows(mode="keep")
        ).pack(side="right", fill="x", expand=True, padx=(5, 0))

        row_btns2 = ttk.Frame(frame_win)
        row_btns2.pack(fill="x", pady=(2, 0))

        self.btn_default = ttk.Button(
            row_btns2,
            text="⟲ Khôi phục kích thước mặc định (1920 × 1080)",
            command=lambda: self.arrange_windows(mode="default")
        )
        self.btn_default.pack(fill="x", expand=True)

        self.def_w_var.trace_add("write", self._update_default_btn_label)
        self.def_h_var.trace_add("write", self._update_default_btn_label)

        # --- THANH TRẠNG THÁI ---
        self.lbl_status = ttk.Label(self.root, text="Trạng thái: Đang tìm AllaLauncher.exe...", foreground="#0052cc")
        self.lbl_status.pack(fill="x", padx=14, pady=(8, 4))

    def set_status(self, text, color="#0052cc"):
        self.root.after(0, lambda: self.lbl_status.config(text=f"Trạng thái: {text}", foreground=color))

    def _update_default_btn_label(self, *_):
        w_txt = self.def_w_var.get().strip()
        h_txt = self.def_h_var.get().strip()
        if w_txt.isdigit() and h_txt.isdigit():
            self.btn_default.config(text=f"⟲ Khôi phục kích thước mặc định ({w_txt} × {h_txt})")
        else:
            self.btn_default.config(text="⟲ Khôi phục kích thước mặc định")

    def browse_exe(self):
        path = filedialog.askopenfilename(
            title="Chọn AllaLauncher.exe",
            filetypes=[("Executable", "AllaLauncher.exe"), ("All EXE", "*.exe")]
        )
        if path:
            self.exe_path.set(os.path.normpath(path))
            self.set_status("Đã chọn file thủ công.", "green")

    def auto_find_exe(self):
        target = "AllaLauncher.exe"
        base_dir = self._get_app_base_dir()

        for root_dir, _, files in os.walk(base_dir):
            if target in files:
                found = os.path.join(root_dir, target)
                self.root.after(0, lambda p=found: self.exe_path.set(p))
                self.set_status(f"Sẵn sàng ({found})", "green")
                return

        for drive in "DEFGHIJKLMNOPQRSTUVWXYZ":
            drive_path = f"{drive}:\\"
            if os.path.exists(drive_path):
                for root_dir, _, files in os.walk(drive_path):
                    if target in files:
                        found = os.path.join(root_dir, target)
                        self.root.after(0, lambda p=found: self.exe_path.set(p))
                        self.set_status(f"Sẵn sàng ({found})", "green")
                        return

        self.set_status("Không tự tìm thấy AllaLauncher.exe, hãy bấm 'Chọn...'", "red")

    def start_launching(self):
        exe = self.exe_path.get().strip()
        if not exe or not os.path.isfile(exe):
            messagebox.showerror("Lỗi", "Đường dẫn AllaLauncher.exe không hợp lệ!")
            return

        try:
            count = int(self.spin_count.get())
            delay = int(self.spin_delay.get())
        except ValueError:
            messagebox.showerror("Lỗi", "Số lượng và độ trễ phải là số nguyên.")
            return

        self.is_launching = True
        self.stop_flag = False
        self.btn_start.config(state="disabled")
        self.btn_stop.config(state="normal")

        threading.Thread(target=self._launch_worker, args=(exe, count, delay), daemon=True).start()

    def stop_launching(self):
        self.stop_flag = True
        self.set_status("Đang dừng quá trình mở...", "#cc6600")

    def _launch_worker(self, exe, count, delay):
        app_dir = os.path.dirname(exe)
        for i in range(1, count + 1):
            if self.stop_flag:
                self.set_status(f"Đã dừng ở cửa sổ {i - 1}/{count}.", "#cc6600")
                break

            try:
                subprocess.Popen([exe], cwd=app_dir)
                self.set_status(f"Đã khởi động: {i}/{count} cửa sổ...", "#0052cc")
            except OSError as e:
                self.set_status(f"Lỗi mở file (Hãy chạy với quyền Admin): {e}", "red")
                break

            if i < count and not self.stop_flag:
                for _ in range(delay * 10):
                    if self.stop_flag:
                        break
                    time.sleep(0.1)
        else:
            self.set_status(f"Hoàn tất! Đã mở đủ {count}/{count} cửa sổ.", "green")

        self.is_launching = False
        self.root.after(0, lambda: self.btn_start.config(state="normal"))
        self.root.after(0, lambda: self.btn_stop.config(state="disabled"))

    @staticmethod
    def _window_sort_key(hwnd, title):
        lower_title = title.lower()
        idx = lower_title.find("alla ai")
        search_part = title[idx + len("alla ai"):] if idx != -1 else title
        numbers = [int(n) for n in re.findall(r"\d+", search_part)]
        if not numbers:
            numbers = [int(n) for n in re.findall(r"\d+", title)]
        has_number_flag = 0 if numbers else 1
        return (has_number_flag, numbers, lower_title, hwnd)

    def get_alla_windows(self):
        windows = []
        WNDENUMPROC = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)

        def enum_cb(hwnd, _):
            if user32.IsWindowVisible(hwnd):
                length = user32.GetWindowTextLengthW(hwnd)
                if length > 0:
                    buff = ctypes.create_unicode_buffer(length + 1)
                    user32.GetWindowTextW(hwnd, buff, length + 1)
                    title = buff.value
                    if "alla ai" in title.lower():
                        windows.append((hwnd, title))
            return True

        user32.EnumWindows(WNDENUMPROC(enum_cb), 0)
        windows.sort(key=lambda item: self._window_sort_key(item[0], item[1]))
        return windows

    def arrange_windows(self, mode="add"):
        windows = self.get_alla_windows()
        if not windows:
            self.set_status("Không tìm thấy cửa sổ 'Alla Ai' nào đang mở!", "red")
            return

        try:
            step_x = int(self.spin_step_x.get())
            step_y = int(self.spin_step_y.get())
            if mode == "add":
                add_w = int(self.spin_add_w.get())
                add_h = int(self.spin_add_h.get())
            elif mode == "default":
                def_w = int(self.spin_def_w.get())
                def_h = int(self.spin_def_h.get())
        except ValueError:
            messagebox.showerror("Lỗi", "Thông số kích thước phải là số nguyên.")
            return

        if mode == "default" and (def_w < 200 or def_h < 150):
            messagebox.showerror("Lỗi", "Kích thước mặc định tối thiểu là 200 × 150 px.")
            return

        start_x = 0 if mode == "default" else 15
        start_y = 0 if mode == "default" else 15
        rect = wintypes.RECT()

        for idx, (hwnd, _) in enumerate(windows):
            user32.ShowWindow(hwnd, SW_RESTORE)
            user32.GetWindowRect(hwnd, ctypes.byref(rect))

            cur_w = rect.right - rect.left
            cur_h = rect.bottom - rect.top

            if mode == "default":
                new_w, new_h = def_w, def_h
            elif mode == "add":
                new_w = max(300, cur_w + add_w)
                new_h = max(200, cur_h + add_h)
            else:
                new_w, new_h = cur_w, cur_h

            pos_x = start_x + idx * step_x
            pos_y = start_y + idx * step_y

            user32.SetWindowPos(hwnd, HWND_TOP, pos_x, pos_y, new_w, new_h, SWP_SHOWWINDOW)

        if mode == "default":
            self.set_status(f"Đã đặt {len(windows)} cửa sổ về {def_w} × {def_h}.", "green")
        elif mode == "add":
            self.set_status(f"Đã tăng (+{add_w}×+{add_h}px) & xếp chồng {len(windows)} cửa sổ.", "green")
        else:
            self.set_status(f"Đã xếp chồng {len(windows)} cửa sổ (giữ nguyên kích thước).", "green")


if __name__ == "__main__":
    root = tk.Tk()
    app = AllaManagerApp(root)
    root.mainloop()