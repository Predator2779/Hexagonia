mergeInto(LibraryManager.library, {
    HexagoniaPerformanceFrame: function (frame, gameTime, x, y, speed, halfHeight, fuel, allBodies,
        activeBodies, fixedSteps, boost, parked, sectorRadius, streamMs, stepMs, immediateMs, queueSize, ageFrames, searches, indexedMs, scanMs, misses, examined, candidates, live, visible, ccd, contacts, poolHits, managed, collections, physicsNs, allocBytes, reduced, shapes) {
        if (typeof window.hexagoniaPerformanceFrame === "function") {
            window.hexagoniaPerformanceFrame(frame, gameTime, x, y, speed, halfHeight, fuel, allBodies,
                activeBodies, fixedSteps, boost, parked, sectorRadius, HEAPU8.length,
                streamMs, stepMs, immediateMs, queueSize, ageFrames, searches, indexedMs, scanMs, misses, examined, candidates, live, visible, ccd, contacts, poolHits, managed, collections, physicsNs, allocBytes, reduced, shapes);
        }
    },
    HexagoniaPerformancePhases: function (frame, interest, regions, selectDeposit, planRegion, generate, pack, unpack, preload, immediateSections, pendingSections, gravity, split, save, restore, gcCollections) {
        if (typeof window.hexagoniaPerformancePhases === "function") {
            window.hexagoniaPerformancePhases(frame, interest, regions, selectDeposit, planRegion, generate, pack, unpack, preload, immediateSections, pendingSections, gravity, split, save, restore, gcCollections);
        }
    }
});
