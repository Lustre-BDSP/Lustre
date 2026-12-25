// MANUAL (edit layer, uDPR - PcIntDiv): UIPagingListView.Setup - the page count's division and remainder must take the shipped
// AArch64 results (a zero divisor gives 0, no exception). The generated body's one division is already guarded and the remainder
// comes from it, so it already behaves that way; graft's check_divs refuses the build if it did not. No code.
