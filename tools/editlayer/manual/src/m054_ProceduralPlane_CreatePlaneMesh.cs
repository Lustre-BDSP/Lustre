// MANUAL (edit layer, uDPR - PcIntDiv): ProceduralPlane.CreatePlaneMesh - uDPR makes the vertex index's division and remainder
// safe for a zero divisor (the shipped AArch64 results). The generated body already guards them (graft's check_divs proves it),
// so nothing is inserted. Descriptor only.
