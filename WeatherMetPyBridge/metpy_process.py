"""
metpy_process.py
----------------
Reads a raw NWS observation JSON written by C#, runs a suite of MetPy
meteorological calculations, and writes the enriched result back for C# to read.

Calculations performed
----------------------
  - Unit conversions (degC->degF, km/h->mph/m/s, Pa->hPa, m->miles)
  - Wind chill            (metpy.calc.windchill)
  - Heat index            (metpy.calc.heat_index)
  - Apparent temperature  (wind chill or heat index depending on conditions)
  - Potential temperature (metpy.calc.potential_temperature)
  - Equiv. potential temp (metpy.calc.equivalent_potential_temperature)
  - Mixing ratio          (metpy.calc.mixing_ratio_from_relative_humidity)
  - Specific humidity     (metpy.calc.specific_humidity_from_mixing_ratio)
  - Vapor pressure        (metpy.calc.vapor_pressure)
  - Saturation vapor pres (metpy.calc.saturation_vapor_pressure)
  - Wind cardinal direction

Usage:
    python3 metpy_process.py <input_json> <output_json>
"""

from __future__ import annotations

import io
import sys
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding="utf-8")
sys.stderr = io.TextIOWrapper(sys.stderr.buffer, encoding="utf-8")

import json
import warnings
from   datetime import datetime, timezone
from   typing import Optional

import metpy.calc as mpcalc
from   metpy.units import units


# -- Helpers -------------------------------------------------------------------

def safe(value, *, digits: int = 2):
    """Return a rounded float or None from a pint Quantity or plain number."""
    if value is None:
        return None
    try:
        mag = value.magnitude if hasattr(value, "magnitude") else float(value)
        if mag != mag:          # NaN check
            return None
        return round(float(mag), digits)
    except Exception:
        return None


def deg_to_cardinal(deg: Optional[float]) -> str:
    """Convert a bearing in degrees to a 16-point cardinal direction string."""
    if deg is None:
        return "N/A"
    dirs = [
        "N","NNE","NE","ENE","E","ESE","SE","SSE",
        "S","SSW","SW","WSW","W","WNW","NW","NNW"
    ]
    idx = round(deg / 22.5) % 16
    return dirs[idx]


# -- Main ----------------------------------------------------------------------

def main() -> None:
    if len(sys.argv) != 3:
        print("Usage: python3 metpy_process.py <input_json> <output_json>", file=sys.stderr)
        sys.exit(1)

    input_path  = sys.argv[1]
    output_path = sys.argv[2]

    print(f"[Python/MetPy] Reading  -> {input_path}")
    with open(input_path, "r", encoding="utf-8") as f:
        data: dict = json.load(f)

    metpy_warnings: list[str] = []

    # -- Pull raw values from JSON ---------------------------------------------
    temp_c_raw   = data.get("temperature_c")        # degC
    dew_c_raw    = data.get("dewpoint_c")            # degC
    rh_raw       = data.get("relative_humidity_pct") # %
    ws_kmh_raw   = data.get("wind_speed_kmh")        # km/h
    pres_pa_raw  = data.get("sea_level_pressure_pa") or data.get("barometric_pressure_pa")
    vis_m_raw    = data.get("visibility_m")          # m
    wind_dir_raw = data.get("wind_direction_deg")

    # -- Attach Pint units -----------------------------------------------------
    temp    = (temp_c_raw  * units.degC)            if temp_c_raw  is not None else None
    dew     = (dew_c_raw   * units.degC)            if dew_c_raw   is not None else None
    rh      = (rh_raw      * units.percent)         if rh_raw      is not None else None
    ws_kmh  = (ws_kmh_raw  * units("km/h"))         if ws_kmh_raw  is not None else None
    ws_ms   = ws_kmh.to("m/s")                      if ws_kmh      is not None else None
    pres    = (pres_pa_raw * units.Pa)              if pres_pa_raw is not None else None
    pres_hPa = pres.to("hPa")                       if pres        is not None else None

    # -- Derived RH (if not given, compute from temp & dewpoint) --------------
    if rh is None and temp is not None and dew is not None:
        try:
            rh = mpcalc.relative_humidity_from_dewpoint(temp, dew)
            metpy_warnings.append("Relative humidity derived from dewpoint (not provided directly).")
        except Exception as exc:
            metpy_warnings.append(f"RH derivation failed: {exc}")

    # -- Wind Chill ------------------------------------------------------------
    wind_chill_c = wind_chill_f = None
    if temp is not None and ws_kmh is not None:
        try:
            with warnings.catch_warnings(record=True) as w:
                warnings.simplefilter("always")
                wc = mpcalc.windchill(temp, ws_kmh, mask_undefined=True)
                wind_chill_c = safe(wc.to("degC"))
                wind_chill_f = safe(wc.to("degF"))
                for warning in w:
                    metpy_warnings.append(f"Wind chill: {warning.message}")
        except Exception as exc:
            metpy_warnings.append(f"Wind chill skipped: {exc}")

    # -- Heat Index ------------------------------------------------------------
    heat_index_c = heat_index_f = None
    if temp is not None and rh is not None:
        try:
            with warnings.catch_warnings(record=True) as w:
                warnings.simplefilter("always")
                hi = mpcalc.heat_index(temp, rh, mask_undefined=True)
                heat_index_c = safe(hi.to("degC"))
                heat_index_f = safe(hi.to("degF"))
                for warning in w:
                    metpy_warnings.append(f"Heat index: {warning.message}")
        except Exception as exc:
            metpy_warnings.append(f"Heat index skipped: {exc}")

    # -- Apparent temperature (feels-like) -------------------------------------
    apparent_temp_c = None
    if temp_c_raw is not None:
        tc = temp_c_raw
        if tc <= 10 and wind_chill_c is not None:
            apparent_temp_c = wind_chill_c
        elif tc >= 27 and heat_index_c is not None:
            apparent_temp_c = heat_index_c
        else:
            apparent_temp_c = round(tc, 2)

    # -- Potential Temperature (theta) ---------------------------------------------
    theta_k = None
    if temp is not None and pres_hPa is not None:
        try:
            theta = mpcalc.potential_temperature(pres_hPa, temp)
            theta_k = safe(theta.to("kelvin"), digits=3)
        except Exception as exc:
            metpy_warnings.append(f"Potential temperature skipped: {exc}")

    # -- Equivalent Potential Temperature (thetae) --------------------------------
    theta_e_k = None
    if temp is not None and dew is not None and pres_hPa is not None:
        try:
            theta_e = mpcalc.equivalent_potential_temperature(pres_hPa, temp, dew)
            theta_e_k = safe(theta_e.to("kelvin"), digits=3)
        except Exception as exc:
            metpy_warnings.append(f"Equiv. potential temperature skipped: {exc}")

    # -- Mixing Ratio ----------------------------------------------------------
    mixing_ratio_g_kg = None
    if rh is not None and temp is not None and pres_hPa is not None:
        try:
            mr = mpcalc.mixing_ratio_from_relative_humidity(pres_hPa, temp, rh)
            mixing_ratio_g_kg = safe(mr.to("g/kg"), digits=3)
        except Exception as exc:
            metpy_warnings.append(f"Mixing ratio skipped: {exc}")

    # -- Specific Humidity -----------------------------------------------------
    specific_humidity_g_kg = None
    if mixing_ratio_g_kg is not None:
        try:
            mr_qty = mixing_ratio_g_kg * units("g/kg")
            sh = mpcalc.specific_humidity_from_mixing_ratio(mr_qty)
            specific_humidity_g_kg = safe(sh.to("g/kg"), digits=3)
        except Exception as exc:
            metpy_warnings.append(f"Specific humidity skipped: {exc}")

    # -- Vapor Pressure & Saturation Vapor Pressure ----------------------------
    vapor_pressure_pa     = None
    sat_vapor_pressure_pa = None
    if temp is not None:
        try:
            svp = mpcalc.saturation_vapor_pressure(temp)
            sat_vapor_pressure_pa = safe(svp.to("Pa"), digits=1)

            if rh is not None:
                vp = rh.to("dimensionless") * svp
                vapor_pressure_pa = safe(vp.to("Pa"), digits=1)
        except Exception as exc:
            metpy_warnings.append(f"Vapor pressure skipped: {exc}")

    # -- Unit conversions ------------------------------------------------------
    temp_f    = safe((temp.to("degF"))        if temp   is not None else None)
    dew_f     = safe((dew.to("degF"))         if dew    is not None else None)
    ws_mph    = safe((ws_kmh.to("mph"))        if ws_kmh is not None else None)
    ws_ms_val = safe(ws_ms)
    pres_hpa_val = safe(pres_hPa)
    vis_miles = safe(vis_m_raw / 1609.344, digits=2) if vis_m_raw is not None else None

    # -- Assemble output -------------------------------------------------------
    output = dict(data)
    output.update({
        "processed_by":                    "Python 3 / MetPy",
        "processed_at":                    datetime.now(timezone.utc).isoformat(),

        # Converted scalars
        "temperature_f":                   temp_f,
        "dewpoint_f":                      dew_f,
        "wind_speed_mph":                  ws_mph,
        "wind_speed_ms":                   ws_ms_val,
        "pressure_hpa":                    pres_hpa_val,
        "visibility_miles":                vis_miles,
        "wind_cardinal":                   deg_to_cardinal(wind_dir_raw),

        # MetPy derived
        "wind_chill_c":                    wind_chill_c,
        "wind_chill_f":                    wind_chill_f,
        "heat_index_c":                    heat_index_c,
        "heat_index_f":                    heat_index_f,
        "apparent_temp_c":                 apparent_temp_c,
        "potential_temperature_k":         theta_k,
        "equivalent_potential_temperature_k": theta_e_k,
        "mixing_ratio_g_per_kg":           mixing_ratio_g_kg,
        "specific_humidity_g_per_kg":      specific_humidity_g_kg,
        "vapor_pressure_pa":               vapor_pressure_pa,
        "saturation_vapor_pressure_pa":    sat_vapor_pressure_pa,

        "metpy_warnings": [w for w in metpy_warnings
                           if "masked element" not in str(w)],
    })

    # Sanitize: replace float NaN/Inf with None so C# System.Text.Json accepts it
    def sanitize(obj):
        if isinstance(obj, dict):
            return {k: sanitize(v) for k, v in obj.items()}
        if isinstance(obj, list):
            return [sanitize(v) for v in obj]
        if isinstance(obj, float) and (obj != obj or obj == float("inf") or obj == float("-inf")):
            return None
        return obj

    output = sanitize(output)

    print(f"[Python/MetPy] Writing  -> {output_path}")
    with open(output_path, "w", encoding="utf-8") as f:
        json.dump(output, f, indent=2)

    print(f"[Python/MetPy] Done OK  ({len(metpy_warnings)} warnings)")


if __name__ == "__main__":
    main()
