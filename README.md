# Heat Exchanger - PicoGK

A C# project for procedural geometric modeling of a heat exchanger based on PicoGK,
generating a lattice-reinforced shell, flow channels, and ports.

## Model Preview

### Cutaway with Bracket
![Cutaway with Bracket](images/cutaway-with-bracket.png)

### Full Solid (without bracket)
![Full Solid](images/full-solid.png)

### Cutaway (without bracket)
![Cutaway](images/cutaway.png)

### Transparent View (without bracket)
![Transparent View](images/full-transparent.png)

## Features

- Procedural modeling with configurable parameters
- Lattice structure for enhanced heat transfer
- Dual-port design for complex flow channels
- Ready for additive manufacturing output



## Project Structure
- `Program.cs` - Entry point
- `ShapeKernel/` - Geometry kernel
- `heat.csproj` / `heat.slnx` - Project & solution files

## Credits
- [PicoGK](https://github.com/leap71/PicoGK) — geometry kernel by LEAP 71 (Apache-2.0), installed via NuGet
- [ShapeKernel](https://github.com/leap71/LEAP71_ShapeKernel) — by LEAP 71 (Apache-0), included as source per official setup
