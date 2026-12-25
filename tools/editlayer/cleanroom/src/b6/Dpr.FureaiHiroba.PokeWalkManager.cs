namespace Dpr.FureaiHiroba
{
    public partial class PokeWalkManager
    {
        /// <summary>Lets a Pokemon join the line that walks behind the player.</summary>
        public void AddPoke(global::Dpr.FureaiHiroba.FureaiPokeModel model)
        {
            bool joins = !PokeWalkers.Contains(model);
            if (joins)
            {
                // Both run code of whoever waits for the end, so they come before anything is set up for the line.
                model.sanpoModel.DeletePair();
                model.walkData.actionModel.corSystem.Cancel();
            }

            model.AI.ChangeState(typeof(global::Dpr.Field.Walking.PokeWalkingState));
            if (!joins)
            {
                return;
            }

            model.controller.SetDebugDrawActive(DrawDebugObjects);
            PokeWalkers.Add(model);
            SortWalkersBySpeed();

            // Gives everyone their place in the new line and the one to follow.
            MyUpdate(0f);

            // The update only ever switches running on, so an old value has to go first.
            model.walkData.isNeedRun = false;
            model.walkData.Update(0f);
        }

        // Fastest first. An insertion sort, because List.Sort may swap Pokemon of equal speed.
        private void SortWalkersBySpeed()
        {
            for (int i = 1; i < PokeWalkers.Count; i++)
            {
                global::Dpr.FureaiHiroba.FureaiPokeModel walker = PokeWalkers[i];
                int place = i;
                while (place > 0 && PokeWalkers[place - 1].walkData.runSpeed < walker.walkData.runSpeed)
                {
                    PokeWalkers[place] = PokeWalkers[place - 1];
                    place--;
                }

                PokeWalkers[place] = walker;
            }
        }
    }
}
