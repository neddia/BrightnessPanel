# Models

The people, animals and props in `models.bin`. All are CC0 (public domain), from [Poly Pizza](https://poly.pizza) unless noted. The KayKit ones are .gltf files: save each as `.glb` with its `.bin` and texture beside it.

| Name | File | Model | By |
|---|---|---|---|
| ranger | man.glb | [Adventurer](https://poly.pizza/m/5EGWBMpuXq) | Quaternius |
| scout | woman.glb | [Adventurer](https://poly.pizza/m/ZwF0K7WBmu) | Quaternius |
| man | man2.glb | [Man](https://poly.pizza/m/HMnuH5geEG) | Quaternius |
| woman | woman2.glb | [Animated Woman](https://poly.pizza/m/9kF7eTDbhO) | Quaternius |
| astronaut | astro.glb | [Astronaut](https://poly.pizza/m/3hC2i0CTuO) | Quaternius |
| frog | frog.glb | [Astronaut](https://poly.pizza/m/0D54W8yfrA) | Quaternius |
| robot | robot.glb | [Animated Robot](https://poly.pizza/m/QCm7qe9uNJ) | Quaternius |
| fox | fox.glb | [Fox](https://poly.pizza/m/Bc97C66HKi) | Quaternius |
| wolf | wolf.glb | [Wolf](https://poly.pizza/m/P1gU3Qkr9r) | Quaternius |
| dog | dog.glb | [Shiba Inu](https://poly.pizza/m/y4wdQpg767) | Quaternius |
| stag | stag.glb | [Stag](https://poly.pizza/m/tQdzbZ1Cmw) | Quaternius |
| deer | deer.glb | [Deer](https://poly.pizza/m/T6Cs7tmMHJ) | Quaternius |
| horse | horse.glb | [Horse](https://poly.pizza/m/qvTrSG9pZF) | Quaternius |
| cow | cow.glb | [Cow](https://poly.pizza/m/26zM1outCr) | Quaternius |
| sheep | sheep.glb | [Sheep](https://poly.pizza/m/C39AUXUUes) | Quaternius |
| llama | llama.glb | [Llama](https://poly.pizza/m/JxVJ9rfWGy) | Quaternius |
| trex | trex.glb | [T-Rex](https://poly.pizza/m/UYtneO5FpF) | Quaternius |
| triceratops | tric.glb | [Triceratops](https://poly.pizza/m/IGvrUqGrRM) | Quaternius |
| boat | boat.glb | [Boat](https://poly.pizza/m/5UEl54KsuC) | Quaternius |
| tent | tent.glb | [Tent](https://poly.pizza/m/5Q7qIrfDxA) | Quaternius |
| fire | fire.glb | [Bonfire](https://poly.pizza/m/Azj9hJwwwG) | Quaternius |
| lantern | lantern.glb | [Lantern](https://poly.pizza/m/CtHBJ1ufeW) | Kay Lousberg |
| pack | pack.glb | [Backpack](https://poly.pizza/m/2g9Jm7kvIU) | Quaternius |
| suitcase | suitcase.glb | [Package](https://poly.pizza/m/kYvD6QCQRd) | Quaternius |
| pickup | pickup.glb | [Pickup Truck](https://poly.pizza/m/qn4grQgHm8) | Quaternius |
| wreckcar | wreckcar.glb | [Broken Car](https://poly.pizza/m/Y67erogmR9) | Quaternius |
| chair | chair.glb | [Bench](https://poly.pizza/m/vfKIesr9bk) | Kenney |
| armchair | armchair.glb | [Chair](https://poly.pizza/m/9kIjuRFMFw) | Quaternius |
| telescope | telescope.glb | [Telescope](https://poly.pizza/m/RjyTCQvA8b) | CreativeTrio |
| rocket | rocket.glb | [Rocket](https://poly.pizza/m/9awwTQWYux) | hat_my_guy |
| shark | shark.glb | [Shark](https://poly.pizza/m/AyHTK3zUSG) | Quaternius |
| marker, ribs, bone, post | gravemarker_A, ribcage, bone_A, post_lantern | [KayKit Halloween Bits](https://github.com/KayKit-Game-Assets/KayKit-Halloween-Bits-1.0) | Kay Lousberg |

To pack them again, save each one under its file name in a folder and run:

```powershell
python tools/models/pack.py <folder> models.bin
```

It needs numpy and Pillow. It bends the people into their poses, keeps only the poses the stories use, and leaves out everything else.
